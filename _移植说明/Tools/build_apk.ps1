<#
  Worst Class Ever - Android 命令行打包
  用法：
    powershell -ExecutionPolicy Bypass -File build_apk.ps1 `
      -Unity "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" `
      -Project "D:\WorstClassEver_Unity\ExportedProject"
#>
param(
    [string]$Unity   = "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe",
    [string]$Project = "."
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $Unity)) {
    Write-Host "[X] 找不到 Unity：$Unity，请用 -Unity 指定路径" -ForegroundColor Red
    exit 2
}
if (-not (Test-Path (Join-Path $Project "Assets"))) {
    Write-Host "[X] 不是 Unity 工程目录：$Project" -ForegroundColor Red
    exit 2
}

$Project = (Resolve-Path $Project).Path
$log = Join-Path $Project "build-android.log"

Write-Host "[1/2] 调用 Unity 构建（首次 IL2CPP 约 15~30 分钟）..." -ForegroundColor Cyan
& $Unity -batchmode -quit `
    -projectPath $Project `
    -executeMethod AndroidBuilder.BuildApk `
    -buildTarget Android `
    -logFile $log
$code = $LASTEXITCODE

Write-Host "[2/2] 退出码 $code，日志：$log" -ForegroundColor Cyan
if ($code -ne 0) {
    Write-Host "--- 日志尾部 ---" -ForegroundColor Yellow
    Get-Content $log -Tail 40
    exit $code
}

$apk = Join-Path $Project "Build\WorstClassEver.apk"
if (Test-Path $apk) {
    $mb = [math]::Round((Get-Item $apk).Length / 1MB, 1)
    Write-Host "OK  $apk  ($mb MB)" -ForegroundColor Green
    Write-Host "安装：adb install -r `"$apk`"" -ForegroundColor Green
} else {
    Write-Host "[!] 未生成 APK，检查日志中的 BuildFailed 原因" -ForegroundColor Yellow
}
