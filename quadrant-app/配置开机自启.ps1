param(
  [switch]$Remove,
  [switch]$DesktopShortcut
)

$ErrorActionPreference = 'Stop'
$exePath = Join-Path $PSScriptRoot 'QuadrantWidget.exe'
$startupDir = [Environment]::GetFolderPath('Startup')
$startupLnk = Join-Path $startupDir '四象限工作台.lnk'
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) '四象限工作台.lnk'

function New-Shortcut($lnkPath, $targetPath, $workDir) {
  $wsh = New-Object -ComObject WScript.Shell
  $sc = $wsh.CreateShortcut($lnkPath)
  $sc.TargetPath = $targetPath
  $sc.WorkingDirectory = $workDir
  $sc.Description = '启动 Windows 四象限原生桌面看板'
  $sc.Save()
}

if ($Remove) {
  if (Test-Path $startupLnk) { Remove-Item $startupLnk -Force; Write-Host "已移除开机自启: $startupLnk" }
  else { Write-Host "未找到开机自启快捷方式。" }
  exit 0
}

New-Shortcut -lnkPath $startupLnk -targetPath $exePath -workDir $PSScriptRoot
Write-Host "已添加开机自启: $startupLnk"

if ($DesktopShortcut) {
  New-Shortcut -lnkPath $desktopLnk -targetPath $exePath -workDir $PSScriptRoot
  Write-Host "已创建桌面快捷方式: $desktopLnk"
}
