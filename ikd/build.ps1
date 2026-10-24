#Requires -Version 5.1
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# 临时目录固定到仓库内：测试与打包会各自起子进程写临时目录，某些环境
# （沙箱 / 受控文件夹 / 受限账户）会拒绝子进程写用户 %TEMP%，导致 I/O
# 测试集体误报“访问被拒绝”。放在仓库内既不受限，也不会留下垃圾。
$env:TMP = Join-Path $PSScriptRoot ".tmp"
$env:TEMP = $env:TMP
New-Item -ItemType Directory -Path $env:TMP -Force | Out-Null

# 空间预检：单文件产物约 36MB，构建/临时解压需要余量
$drive = (Get-Item $PSScriptRoot).PSDrive
if ($drive.Free -ne $null -and $drive.Free -lt 500MB) {
    Write-Warning "驱动器 $($drive.Name) 剩余空间仅 $([math]::Round($drive.Free / 1MB, 0)) MB，构建可能失败"
}

Write-Host "== restore / build =="
dotnet build ikd.slnx -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== tests =="
dotnet run --project tests\Ikd.Tests\Ikd.Tests.csproj -c Release --no-build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== publish ikd.exe =="
$dist = Join-Path $PSScriptRoot "dist"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
dotnet publish src\Ikd.Cli\Ikd.Cli.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $dist
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$ikd = Join-Path $dist "ikd.exe"
if (-not (Test-Path $ikd)) { Write-Error "未生成 $ikd"; exit 1 }

# geometry.ikd 是纯库（无 main），不参与直接运行
$appExamples = @(
    "hello.ikd", "shapes.ikd", "generics.ikd", "oo.ikd",
    "app.ikd", "closures.ikd", "match.ikd", "errors.ikd", "flow.ikd",
    "macro.ikd", "http.ikd", "files.ikd", "override.ikd", "bytes.ikd", "box.ikd", "struct.ikd", "colourfulx.ikd"
)

Write-Host "== ikd version =="
& $ikd version
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== examples: check =="
Get-ChildItem (Join-Path $PSScriptRoot "examples") -Filter *.ikd | ForEach-Object {
    Write-Host "-- check $($_.Name)"
    & $ikd check $_.FullName
    if ($LASTEXITCODE -ne 0) { Write-Error "检查失败: $($_.Name)"; exit $LASTEXITCODE }
}

Write-Host "== examples: run =="
foreach ($e in $appExamples) {
    Write-Host "-- run $e"
    & $ikd run (Join-Path "examples" $e)
    if ($LASTEXITCODE -ne 0) { Write-Error "示例失败: $e"; exit $LASTEXITCODE }
}

Write-Host "== examples: build to exe + smoke =="
$exeDir = Join-Path $dist "examples"
New-Item -ItemType Directory -Path $exeDir -Force | Out-Null
foreach ($e in $appExamples) {
    $out = Join-Path $exeDir ($e -replace '\.ikd$', '.exe')
    Write-Host "-- build $e -> $($e -replace '\.ikd$', '.exe')"
    & $ikd build (Join-Path "examples" $e) -o $out
    if ($LASTEXITCODE -ne 0) { Write-Error "打包失败: $e"; exit $LASTEXITCODE }
    & $out
    if ($LASTEXITCODE -ne 0) { Write-Error "打包出的 exe 运行失败: $e"; exit $LASTEXITCODE }
}

Write-Host "== 零依赖冒烟（把 ikd.exe 拷到临时目录） =="
# 注意：C 盘可能接近满，临时目录放在产物目录下（D 盘）
$smoke = Join-Path $dist "smoke-tmp"
New-Item -ItemType Directory -Path $smoke -Force | Out-Null
try {
    Copy-Item $ikd (Join-Path $smoke "ikd.exe")
    $helloSrc = Join-Path $PSScriptRoot "examples\hello.ikd"
    & (Join-Path $smoke "ikd.exe") run $helloSrc
    if ($LASTEXITCODE -ne 0) { Write-Error "零依赖 run 失败"; exit $LASTEXITCODE }
    Push-Location $smoke
    try {
        & .\ikd.exe build $helloSrc -o smoke.exe
        if ($LASTEXITCODE -ne 0) { Write-Error "零依赖 build 失败"; exit $LASTEXITCODE }
        & .\smoke.exe
        if ($LASTEXITCODE -ne 0) { Write-Error "零依赖 smoke.exe 失败"; exit $LASTEXITCODE }
    }
    finally { Pop-Location }
}
finally {
    if (Test-Path $smoke) { Remove-Item $smoke -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host ""
Write-Host "完成。产物:"
Write-Host "  $ikd"
Write-Host "  $exeDir"
exit 0
