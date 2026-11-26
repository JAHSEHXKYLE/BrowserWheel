param(
    [string]$OutExe = ""
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) {
    throw "未找到 Windows 内置 .NET Framework 4.x 编译器: $Csc"
}

$DistDir = Join-Path $Root "dist"
$ResDir = Join-Path $Root "resources"
$IconPath = Join-Path $ResDir "app.ico"
$ManifestPath = Join-Path $Root "app.manifest"
if ([string]::IsNullOrWhiteSpace($OutExe)) {
    $OutExe = Join-Path $DistDir "BrowserWheel.exe"
}
$BootstrapExe = Join-Path $DistDir "BrowserWheel_bootstrap.exe"

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
New-Item -ItemType Directory -Force -Path $ResDir | Out-Null

$SrcFiles = Get-ChildItem (Join-Path $Root "src") -Filter "*.cs" | ForEach-Object { $_.FullName }
$CommonArgs = @(
    "/nologo",
    "/optimize+",
    "/platform:anycpu",
    "/utf8output",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Web.Extensions.dll",
    "/r:System.Windows.Forms.dll",
    "/win32manifest:$ManifestPath"
)

Write-Host "[1/3] 生成多分辨率矢量应用图标 (resources\app.ico)..."
& $Csc @CommonArgs "/target:exe" "/out:$BootstrapExe" @SrcFiles
if ($LASTEXITCODE -ne 0) { throw "引导编译失败" }

& $BootstrapExe --generate-icon $IconPath
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $IconPath)) { throw "生成应用图标失败" }
Remove-Item -Force $BootstrapExe -ErrorAction SilentlyContinue

Write-Host "[2/3] 编译正式可执行程序 ($OutExe)..."
& $Csc @CommonArgs "/target:winexe" "/win32icon:$IconPath" "/out:$OutExe" @SrcFiles
if ($LASTEXITCODE -ne 0) {
    throw "正式编译失败（如果 BrowserWheel.exe 正在托盘运行，请先右键托盘退出后再重新编译，或使用 -OutExe 指定其他输出文件名）"
}

$FileInfo = Get-Item $OutExe
Write-Host "[3/3] 编译成功: $($FileInfo.FullName) ($([Math]::Round($FileInfo.Length / 1KB, 1)) KB)"
