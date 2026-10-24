# selfhost/verify.ps1 — 自举验收脚本
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File selfhost\verify.ps1
#
# 检查内容：
#   1. 每个示例用 C# 编译器与 ikd 编译器产出的 IKDB 逐字节一致（macro 只查运行输出）；
#   2. 自举不动点：C# 编出的 stage1 == ikd 编出的 stage2 == stage2 编出的 stage3；
#   3. 用 ikd 编译器把 hello.ikd 打包成独立 exe 并运行；
#   4. Stage 5：stage2 把自己打包成发布级编译器 dist\ikd-self.exe，
#      并对产物做镜像比对与不动点验证。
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

# ---- 4) Stage 5：用 stage2（ikd 编译器自己）构建发布级编译器 dist\ikd-self.exe ----
if ((Test-Path "dist\ikd.exe") -and (Test-Path "$tmp\stage2.ikdb")) {
    # 纯自产：stage2 编译自己的源码并打包到 dist\ikd.exe 副本上
    & dotnet $Ikd run "$tmp\stage2.ikdb" exe selfhost\main.ikd "dist\ikd-self.exe" dist\ikd.exe *> $null
    Check "selfhost:pack" (Test-Path "dist\ikd-self.exe")

    # 产物可用：编译 box.ikd，与 C# 编译器镜像逐字节一致
    & "dist\ikd-self.exe" compile examples\box.ikd "$tmp\box.self.ikdb" *> $null
    & dotnet $Ikd build examples\box.ikd -o "$tmp\box.cs.ikdb" *> $null
    Check "selfhost:image:box" (SameFile "$tmp\box.cs.ikdb" "$tmp\box.self.ikdb")

    # 不动点（经打包 exe）：ikd-self.exe 编译自己 == stage1
    & "dist\ikd-self.exe" compile selfhost\main.ikd "$tmp\stage2b.ikdb" *> $null
    Check "selfhost:fixpoint" (SameFile "$tmp\stage1.ikdb" "$tmp\stage2b.ikdb")

    # 产物可用：把 hello.ikd 打包成独立 exe 并运行
    & "dist\ikd-self.exe" exe examples\hello.ikd "$tmp\hello2.exe" dist\ikd.exe *> $null
    $out2 = (& "$tmp\hello2.exe") -join "`n"
    Check "selfhost:exe:hello" ($out2 -match "Hello, ikd!")
} else {
    "SKIP  selfhost:*（需要 dist\ikd.exe 与 stage2.ikdb）"
}

if ($script:failed -gt 0) {
    "失败 $($script:failed) 项"
    exit 1
}
"全部通过"
