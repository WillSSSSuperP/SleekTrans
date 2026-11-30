# 下载 SleekTrans 需要的大模型（Qwen2.5-1.5B-Instruct Q4_K_M，约 1.0 GB）
#
# OCR 模型和词典已经随仓库提供，只有这个 GGUF 体积太大不进仓库。
#
# 用法（在仓库根目录）：
#   powershell -ExecutionPolicy Bypass -File scripts\download-models.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\download-models.ps1 -Dest C:\SleekTrans
#
# 默认下载到 src\SleekTrans\models\gguf\，这样 dotnet publish 会自动带上。

param(
    [string]$Dest = ""
)

$ErrorActionPreference = "Stop"

$root = if ($Dest) { $Dest } else { Join-Path (Split-Path $PSScriptRoot -Parent) "src\SleekTrans" }
$ggufDir = Join-Path $root "models\gguf"
New-Item -ItemType Directory -Force -Path $ggufDir | Out-Null

$file = "qwen2.5-1.5b-instruct-q4_k_m.gguf"
$expectBytes = 1117320736
$out = Join-Path $ggufDir $file
$url = "https://hf-mirror.com/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/$file"

if (Test-Path $out) {
    $have = (Get-Item $out).Length
    if ($have -eq $expectBytes) {
        Write-Host "已经下载好了：$out" -ForegroundColor Green
        return
    }
    Write-Host "发现不完整的文件（$have / $expectBytes 字节），继续下载…" -ForegroundColor Yellow
}

Write-Host "从 hf-mirror 下载 $file …" -ForegroundColor Cyan
Write-Host "  目标：$out"

& curl.exe -L -C - --retry 3 --retry-delay 2 -o $out $url
if ($LASTEXITCODE -ne 0) {
    Write-Host "下载失败（curl 退出码 $LASTEXITCODE）。可以手动从下面地址下载后放到 $ggufDir：" -ForegroundColor Red
    Write-Host "  $url"
    exit 1
}

$size = (Get-Item $out).Length
if ($size -ne $expectBytes) {
    Write-Host "文件大小不对：$size / $expectBytes，可能没下完，重跑一次本脚本会续传。" -ForegroundColor Red
    exit 1
}

Write-Host "完成：$out ($([math]::Round($size/1MB,1)) MB)" -ForegroundColor Green
