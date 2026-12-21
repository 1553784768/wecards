param(
  [switch]$NonInteractive,
  [switch]$RegisterObsidian,
  [switch]$DesktopShortcut,
  [switch]$AutoStart,
  [switch]$NoQuadrant,
  [string]$WxExportDir = "",
  [string]$DefaultAi = ""
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RootDir = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$VaultName = "四象限工作台"
$VaultDir = Join-Path $RootDir "vaults\$VaultName"
$ToolsDir = Join-Path $RootDir "tools"
$QuadrantDir = Join-Path $RootDir "quadrant-app"
$BackupDir = Join-Path $RootDir "backups"
$SkeletonDir = Join-Path $RootDir "templates\vault_skeleton"
$Today = (Get-Date).ToString("yyyy-MM-dd")

function Write-Utf8NoBom([string]$Path, [string]$Text) {
  $enc = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText($Path, $Text, $enc)
}

function Find-RealPython {
  $candidates = @()
  foreach ($v in @("Python314","Python313","Python312","Python311","Python310","Python39")) {
    $candidates += "C:\$v\python.exe"
    $candidates += Join-Path $env:LOCALAPPDATA "Programs\Python\$v\python.exe"
  }
  foreach ($p in $candidates) {
    if (Test-Path $p) { return $p }
  }
  try {
    $wh = & where.exe python 2>$null
    foreach ($line in $wh) {
      $c = $line.Trim()
      if ($c -and ($c -notmatch "WindowsApps") -and (Test-Path $c)) { return $c }
    }
  } catch {}
  return ""
}

function Find-ObsidianExe {
  foreach ($p in @(
    (Join-Path $env:LOCALAPPDATA "Programs\obsidian\Obsidian.exe"),
    (Join-Path $env:LOCALAPPDATA "Obsidian\Obsidian.exe"),
    "C:\Program Files\Obsidian\Obsidian.exe",
    "D:\Program Files\Obsidian\Obsidian.exe",
    "D:\Obsidian\Obsidian.exe"
  )) {
    if (Test-Path $p) { return $p }
  }
  return ""
}

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host "   四象限工作台 · Windows 一键初始化安装器" -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host "工作区目录: $RootDir"

# 1. Detect local environment
$PythonExe = Find-RealPython
$ObsidianExe = Find-ObsidianExe
$NodeCmd = Get-Command node -ErrorAction SilentlyContinue
$GeminiCmd = Get-Command gemini -ErrorAction SilentlyContinue
$AgyExe = Join-Path $env:LOCALAPPDATA "Programs\Antigravity\Antigravity.exe"
if (-not (Test-Path $AgyExe)) { $AgyExe = "" }
$DsExe = Join-Path $env:LOCALAPPDATA "Programs\DeepSeek Harness\DeepSeek Harness.exe"
if (-not (Test-Path $DsExe)) { $DsExe = "" }
$WbExe = "C:\Program Files\WorkBuddy\WorkBuddy.exe"
if (-not (Test-Path $WbExe)) { $WbExe = "C:\Program Files\WorkBuddyAI\WorkBuddyAI.exe" }
if (-not (Test-Path $WbExe)) { $WbExe = "" }

Write-Host "`n[1/5] 本机环境检测：" -ForegroundColor Yellow
Write-Host ("  Python      : " + $(if ($PythonExe) { $PythonExe } else { "未检测到（请先安装 Python 3.9+）" }))
Write-Host ("  Obsidian    : " + $(if ($ObsidianExe) { $ObsidianExe } else { "未检测到（初始化会继续；好友人物卡最终在 Obsidian 中查看，请安装：https://obsidian.md/download）" }))
Write-Host ("  Node.js     : " + $(if ($NodeCmd) { $NodeCmd.Source } else { "未安装（仅 Gemini CLI 需要）" }))
Write-Host ("  Gemini CLI  : " + $(if ($GeminiCmd) { $GeminiCmd.Source } else { "未安装（可选）" }))
Write-Host ("  Antigravity : " + $(if ($AgyExe) { $AgyExe } else { "未检测到" }))
Write-Host ("  DeepSeek(ds): " + $(if ($DsExe) { $DsExe } else { "未检测到" }))
Write-Host ("  WorkBuddy   : " + $(if ($WbExe) { $WbExe } else { "未检测到" }))

if (-not $PythonExe) {
  Write-Host "`n[错误] 未检测到可用的 Python 3.9+。请先从 https://www.python.org/downloads/ 安装并勾选 Add python.exe to PATH，然后重新运行 scripts\setup.ps1。" -ForegroundColor Red
  exit 1
}

# 2. Choose default AI & WeChat plain-text export root
if (-not $DefaultAi) {
  if ($AgyExe) { $DefaultAi = "antigravity" }
  elseif ($GeminiCmd) { $DefaultAi = "gemini_cli" }
  elseif ($DsExe) { $DefaultAi = "ds" }
  else { $DefaultAi = "gemini_web" }
}
if (-not $WxExportDir) {
  if (Test-Path "D:\Wechat text") { $WxExportDir = "D:\Wechat text" }
  else { $WxExportDir = Join-Path $RootDir "Wechat text" }
}

$EnableQuadrant = -not $NoQuadrant
if (-not $NonInteractive) {
  Write-Host "`n[配置确认] 直接按回车采用括号内默认值：" -ForegroundColor Cyan
  $aiIn = Read-Host "默认 AI [antigravity / gemini_cli / gemini_web / claude / ds / workbuddy] (默认: $DefaultAi)"
  if ($aiIn -and @("antigravity","gemini_cli","gemini_web","claude","ds","workbuddy") -contains $aiIn.Trim()) {
    $DefaultAi = $aiIn.Trim()
  }
  $wxIn = Read-Host "微信纯文本 Markdown 导出目录（无则回车跳过）(默认: $WxExportDir)"
  if ($wxIn.Trim()) { $WxExportDir = $wxIn.Trim() }
  $ansQuad = Read-Host "是否启用「四象限工作台」桌面看板 + 待办提醒？(Y/n，默认 Y；选 n 则只建 Obsidian 库和人物卡工具)"
  if ($ansQuad -and $ansQuad.Trim().ToLower() -match '^(n|no)$') { $EnableQuadrant = $false }
}

# 3. Deploy vault skeleton (never overwrite existing vault)
Write-Host "`n[2/5] 初始化 Obsidian 单库主库..." -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
if (Test-Path $VaultDir) {
  Write-Host "  已存在主库目录 $VaultDir，跳过骨架复制（绝不覆盖你的已有笔记）。" -ForegroundColor Green
} else {
  New-Item -ItemType Directory -Force -Path $VaultDir | Out-Null
  robocopy $SkeletonDir $VaultDir /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
  if ($LASTEXITCODE -ge 8) { throw "复制主库骨架失败 (robocopy exit $LASTEXITCODE)" }

  # Replace placeholders in all .md files inside newly created vault
  $map = @{
    "{{VAULT_ROOT}}"    = $VaultDir
    "{{ROOT_DIR}}"      = $RootDir
    "{{TOOLS_DIR}}"     = $ToolsDir
    "{{QUADRANT_DIR}}"  = $QuadrantDir
    "{{BACKUP_DIR}}"    = $BackupDir
    "{{WX_EXPORT_DIR}}" = $WxExportDir
    "{{DATE}}"          = $Today
  }
  Get-ChildItem $VaultDir -Recurse -Filter *.md | ForEach-Object {
    $orig = [System.IO.File]::ReadAllText($_.FullName, [System.Text.Encoding]::UTF8)
    $txt = $orig
    foreach ($kv in $map.GetEnumerator()) {
      $txt = $txt.Replace($kv.Key, $kv.Value)
    }
    if ($txt -ne $orig) {
      Write-Utf8NoBom $_.FullName $txt
    }
  }
  Write-Host "  已生成主库并完成路径替换: $VaultDir" -ForegroundColor Green
}

# 4. Generate quadrant-app/config.json & initialize todos.json（仅当启用四象限工作台）
if ($EnableQuadrant) {
Write-Host "`n[3/5] 生成桌面看板配置并初始化待办数据..." -ForegroundColor Yellow
$cfgObj = [ordered]@{
  port             = 18421
  defaultAi        = $DefaultAi
  vaultName        = $VaultName
  vaultRoot        = $VaultDir
  aiWorkdir        = $VaultDir
  folders          = @($VaultDir, (Join-Path $VaultDir "00_总控台"), (Join-Path $VaultDir "01_关系库"))
  rootAgents       = (Join-Path $VaultDir "AGENTS.md")
  hubAgents        = (Join-Path $VaultDir "00_总控台\AGENTS.md")
  relationAgents   = (Join-Path $VaultDir "01_关系库\AGENTS.md")
  remPy            = (Join-Path $ToolsDir "rem.py")
  remCmd           = (Join-Path $ToolsDir "rem.cmd")
  wxArchivePy      = (Join-Path $ToolsDir "wx_archive.py")
  wxArchiveCmd     = (Join-Path $ToolsDir "wx-archive.cmd")
  wxExportRoots    = @($WxExportDir)
  wechatArchive    = $true
  geminiWebUrl     = "https://gemini.google.com/app"
  geminiCliCommand = "gemini"
  pythonExe        = $PythonExe
  antigravityExe   = $AgyExe
  dsExe            = $DsExe
  workbuddyExe     = $WbExe
}
$cfgJson = $cfgObj | ConvertTo-Json -Depth 4
Write-Utf8NoBom (Join-Path $QuadrantDir "config.json") ($cfgJson + "`n")

$env:PYTHONUTF8 = "1"
$env:QUADRANT_VAULT_ROOT = $VaultDir
$setupOut = & $PythonExe -X utf8 (Join-Path $ToolsDir "rem.py") setup
Write-Host "  rem setup => $setupOut" -ForegroundColor Green

# Seed a recurring Sunday weekly review todo ONLY if todo list is completely empty
$fetchObj = (& $PythonExe -X utf8 (Join-Path $ToolsDir "rem.py") fetch) | ConvertFrom-Json
$totalTodos = 0
foreach ($p in $fetchObj.lists.PSObject.Properties) { $totalTodos += $p.Value.Count }
if ($totalTodos -eq 0) {
  $daysToSun = (7 - [int](Get-Date).DayOfWeek) % 7
  if ($daysToSun -eq 0) { $daysToSun = 7 }
  $nextSun = (Get-Date).AddDays($daysToSun).ToString("yyyy-MM-dd")
  $wkId = (& $PythonExe -X utf8 (Join-Path $ToolsDir "rem.py") add --plain "重要不紧急" "做周复盘（对 AI 说「做周复盘」，并清理灵感池）" $nextSun).Trim()
  if ($wkId) {
    & $PythonExe -X utf8 (Join-Path $ToolsDir "rem.py") weekly $wkId $nextSun "21:00" | Out-Null
    Write-Host "  已预置每周日晚周复盘循环提醒 ($nextSun 21:00)" -ForegroundColor Green
  }
}
} else {
  Write-Host "`n[3/5] 未启用四象限工作台：跳过桌面看板配置与待办初始化（以后重新运行本脚本并在询问时选 Y，或去掉 -NoQuadrant 即可启用）。" -ForegroundColor Yellow
}

# Verify wx-archive doctor
$wxDoc = & $PythonExe -X utf8 (Join-Path $ToolsDir "wx_archive.py") doctor
Write-Host "  wx-archive doctor => OK" -ForegroundColor Green

# 5. Optional: Compile widget if exe missing, register Obsidian vault, shortcuts
Write-Host "`n[4/5] 检查桌面看板程序与 Obsidian 注册..." -ForegroundColor Yellow
$widgetExe = Join-Path $QuadrantDir "QuadrantWidget.exe"
if ($EnableQuadrant) {
  if (-not (Test-Path $widgetExe)) {
    Write-Host "  正在用 Windows 内置 C# 编译器编译原生桌面看板..."
    & (Join-Path $QuadrantDir "编译桌面看板.bat")
  }
  if (Test-Path $widgetExe) {
    Write-Host "  原生桌面看板已就绪: $(Join-Path $QuadrantDir '四象限桌面看板.exe')" -ForegroundColor Green
  }
} else {
  Write-Host "  未启用四象限工作台：跳过桌面看板检查。" -ForegroundColor DarkGray
}

$doObs = $RegisterObsidian.IsPresent
if (-not $NonInteractive) {
  $ansObs = Read-Host "是否自动将「$VaultName」注册到本机 Obsidian 仓库列表？(Y/n，默认 Y；请先关闭 Obsidian)"
  if (-not $ansObs -or $ansObs.Trim().ToLower() -eq "y") { $doObs = $true }
}
if ($doObs) {
  $obsJson = Join-Path $env:APPDATA "obsidian\obsidian.json"
  if (Get-Process -Name "Obsidian" -ErrorAction SilentlyContinue) {
    Write-Host "  [提示] 检测到 Obsidian 正在运行，跳过自动改写 obsidian.json（避免被内存覆盖）。请直接在 Obsidian 里选「打开文件夹作为仓库」→ $VaultDir" -ForegroundColor Yellow
  } else {
    $obsDir = Split-Path $obsJson -Parent
    New-Item -ItemType Directory -Force -Path $obsDir | Out-Null
    if (Test-Path $obsJson) {
      Copy-Item $obsJson (Join-Path $BackupDir "obsidian.json.$Today.bak") -Force
      $obsData = ([System.IO.File]::ReadAllText($obsJson, [System.Text.Encoding]::UTF8)) | ConvertFrom-Json
    } else {
      $obsData = [PSCustomObject]@{ vaults = [PSCustomObject]@{} }
    }
    $existsId = $null
    foreach ($prop in $obsData.vaults.PSObject.Properties) {
      if ($prop.Value.path -and ($prop.Value.path.ToLower() -eq $VaultDir.ToLower())) {
        $existsId = $prop.Name
      }
      if ($prop.Value.PSObject.Properties["open"]) {
        $prop.Value.PSObject.Properties.Remove("open")
      }
    }
    if (-not $existsId) {
      $existsId = ([guid]::NewGuid().ToString("N")).Substring(0, 16)
    }
    $ts = [int64](([DateTimeOffset]::UtcNow).ToUnixTimeMilliseconds())
    $entry = [PSCustomObject]@{ path = $VaultDir; ts = $ts; open = $true }
    if ($obsData.vaults.PSObject.Properties[$existsId]) {
      $obsData.vaults.$existsId = $entry
    } else {
      $obsData.vaults | Add-Member -NotePropertyName $existsId -NotePropertyValue $entry
    }
    Write-Utf8NoBom $obsJson ($obsData | ConvertTo-Json -Depth 5 -Compress)
    Write-Host "  已注册到 Obsidian 仓库列表: $VaultDir" -ForegroundColor Green
  }
}

$doShortcut = $DesktopShortcut.IsPresent
$doAuto = $AutoStart.IsPresent
if ($EnableQuadrant -and -not $NonInteractive) {
  $ansSc = Read-Host "是否创建桌面快捷方式？(Y/n，默认 Y)"
  if (-not $ansSc -or $ansSc.Trim().ToLower() -eq "y") { $doShortcut = $true }
  $ansAu = Read-Host "是否设置桌面看板开机自启？(y/N，默认 N)"
  if ($ansAu -and $ansAu.Trim().ToLower() -eq "y") { $doAuto = $true }
}
if (-not $EnableQuadrant) { $doShortcut = $false; $doAuto = $false }

if ($doShortcut) {
  $wsh = New-Object -ComObject WScript.Shell
  $lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) "四象限工作台.lnk"
  $sc = $wsh.CreateShortcut($lnk)
  $sc.TargetPath = $widgetExe
  $sc.WorkingDirectory = $QuadrantDir
  $sc.Description = "启动 Windows 四象限原生桌面看板"
  $sc.Save()
  Write-Host "  已创建桌面快捷方式: $lnk" -ForegroundColor Green
}
if ($doAuto) {
  & (Join-Path $QuadrantDir "配置开机自启.ps1")
}

# Record installation log
Write-Host "`n[5/5] 写入安装记录..." -ForegroundColor Yellow
$logPath = Join-Path $RootDir "安装记录.md"
$logAppend = @"

## $Today · 本机初始化完成

- 主库路径：``$VaultDir``
- Python：``$PythonExe``
- 默认 AI：``$DefaultAi``
- 微信纯文本归档目录：``$WxExportDir``
- 四象限工作台（桌面看板+待办）：``$(if ($EnableQuadrant) { '已启用' } else { '未启用' })``
"@
[System.IO.File]::AppendAllText($logPath, $logAppend, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "`n=====================================================" -ForegroundColor Green
Write-Host "  初始化完成！接下来你可以：" -ForegroundColor Green
if ($EnableQuadrant) {
Write-Host "  1. 双击 quadrant-app\四象限桌面看板.exe 打开桌面看板" -ForegroundColor Green
Write-Host "  2. 打开 Obsidian 即可直接进入「$VaultName」" -ForegroundColor Green
Write-Host "  3. 日常口令见主库 00_总控台\00_口令卡.md" -ForegroundColor Green
} else {
Write-Host "  1. 打开 Obsidian 即可直接进入「$VaultName」（未启用四象限看板）" -ForegroundColor Green
Write-Host "  2. 日常口令见主库 00_总控台\00_口令卡.md" -ForegroundColor Green
Write-Host "  3. 想启用四象限桌面看板时，重新运行本脚本并在询问时选 Y 即可" -ForegroundColor Green
}
Write-Host "=====================================================" -ForegroundColor Green
