$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$cfgPath = Join-Path $Root "quadrant-app\config.json"
$PythonExe = ""
$VaultDir = ""
if (Test-Path $cfgPath) {
  try {
    $cfg = ([System.IO.File]::ReadAllText($cfgPath, [System.Text.Encoding]::UTF8)) | ConvertFrom-Json
    $PythonExe = $cfg.pythonExe
    $VaultDir = $cfg.vaultRoot
  } catch { }
}
if (-not $PythonExe -or -not (Test-Path $PythonExe)) {
  $cmd = Get-Command python -ErrorAction SilentlyContinue
  if ($cmd -and ($cmd.Source -notmatch "WindowsApps")) { $PythonExe = $cmd.Source }
}
if (-not $PythonExe) {
  Write-Host "[错误] 未找到 Python，请先安装 Python 3.9+（安装时勾选 Add python.exe to PATH）。" -ForegroundColor Red
  exit 1
}
if (-not $VaultDir) { $VaultDir = Join-Path $Root "vaults\四象限工作台" }
if (-not (Test-Path $VaultDir)) {
  Write-Host "[!] 未找到主库：$VaultDir，请先运行根目录的 scripts\setup.ps1。" -ForegroundColor Yellow
  exit 1
}
Write-Host "使用 Python: $PythonExe"
Write-Host "目标库: $VaultDir"
& $PythonExe -X utf8 (Join-Path $PSScriptRoot "make_cards.py") --vault $VaultDir @args
