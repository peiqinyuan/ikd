# selfhost/verify.ps1 — 自举验收脚本
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File selfhost\verify.ps1
#
# 检查内容：
#   1. 每个示例用 C# 编译器与 ikd 编译器产出的 IKDB 逐字节一致（macro 只查运行输出）；
#   2. 自举不动点：C# 编出的 stage1 == ikd 编出的 stage2 == stage2 编出的 stage3；
#   3. 用 ikd 编译器把 hello.ikd 打包成独立 exe 并运行。
#
# 整个脚本需要十几分钟（自举编译器跑在 C# VM 上，编译自身约 4-5 分钟/次）。

param(
    [string]$Ikd = "src\Ikd.Cli\bin\Release\net10.0\ikd.dll"
)

$ErrorActionPreference = "Stop"
Set-Location (Split-Path $PSScriptRoot -Parent)

$tmp = ".tmp\selfhost"
New-Item -ItemType Directory -Force $tmp | Out-Null
$script:failed = 0

function Check($name, $ok, $detail = "") {
    if ($ok) { "PASS  $name" }
    else { "FAIL  $name  $detail"; $script:failed = $script:failed + 1 }
}

function SameFile($x, $y) {
    if (-not (Test-Path $x) -or -not (Test-Path $y)) { return $false }
    $a = [IO.File]::ReadAllBytes((Resolve-Path $x).Path)
    $b = [IO.File]::ReadAllBytes((Resolve-Path $y).Path)
    if ($a.Length -ne $b.Length) { return $false }
    for ($i = 0; $i -lt $a.Length; $i++) { if ($a[$i] -ne $b[$i]) { return $false } }
    return $true
}

function RunCapture($exe, [string[]]$arguments) {
    $old = [Console]::Out
    $sw = New-Object IO.StringWriter
    [Console]::SetOut($sw)
    try { & $exe @arguments | Out-Null } finally { [Console]::SetOut($old) }
    return $sw.ToString()
}

# ---- 1) 示例镜像逐字节 ----
foreach ($f in Get-ChildItem examples -Filter *.ikd | Sort-Object Name) {
    $n = $f.BaseName
    & dotnet $Ikd build $f.FullName -o "$tmp\$n.cs.ikdb" *> $null
    & dotnet $Ikd run selfhost\main.ikd compile $f.FullName "$tmp\$n.sh.ikdb" *> $null
    Check "image:$n" (SameFile "$tmp\$n.cs.ikdb" "$tmp\$n.sh.ikdb")
}

# ---- 2) 自举不动点 ----
& dotnet $Ikd build selfhost\main.ikd -o "$tmp\stage1.ikdb" *> $null
& dotnet $Ikd run selfhost\main.ikd compile selfhost\main.ikd "$tmp\stage2.ikdb" *> $null
Check "fixpoint:stage1==stage2" (SameFile "$tmp\stage1.ikdb" "$tmp\stage2.ikdb")

& dotnet $Ikd run "$tmp\stage2.ikdb" compile selfhost\main.ikd "$tmp\stage3.ikdb" *> $null
Check "fixpoint:stage2==stage3" (SameFile "$tmp\stage2.ikdb" "$tmp\stage3.ikdb")

# ---- 3) 自举打包 exe ----
if (Test-Path "dist\ikd.exe") {
    & dotnet $Ikd run selfhost\main.ikd exe examples\hello.ikd "$tmp\hello.exe" dist\ikd.exe *> $null
    $out = (& "$tmp\hello.exe") -join "`n"
    Check "exe:hello" ($out -match "Hello, ikd!")
} else {
    "SKIP  exe:hello（没有 dist\ikd.exe，请先运行 build.ps1）"
}

if ($script:failed -gt 0) {
    "失败 $($script:failed) 项"
    exit 1
}
"全部通过"
