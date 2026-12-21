# 微信人物卡 · Windows 复刻包 — 安装剧本与工作区入口

> 完整部署说明见根目录 `README.md`（给 WorkBuddy 的步骤版）与 `00_先看我_Windows安装说明.md`（给用户看的版本）。

> 适用于 **WorkBuddy / Antigravity（反重力）/ Gemini CLI / Claude Code / Codex / DeepSeek Harness**。

## 一、如果你是第一次在这台 Windows 电脑上初始化

1. **优先推荐**：由你协助运行根目录的初始化脚本（或让用户在解压目录打开 PowerShell 运行）：
   ```powershell
   powershell -ExecutionPolicy Bypass -File "<本文件夹>\scripts\setup.ps1"
   ```
2. 执行前先检查本机环境（只读）：Python 3.9+、Obsidian 1.9+、Node.js（可选）、已安装的 AI 客户端（WorkBuddy / Antigravity / Gemini CLI / DeepSeek Harness 等）。
3. **安全原则**：
   - 不覆盖已存在的 `vaults\四象限工作台\`；
   - 修改 `%APPDATA%\obsidian\obsidian.json` 前必须先备份，且确认 Obsidian 已退出；
   - 默认通过 `tools\wx-archive.cmd` 只读纯文本归档目录；若用户明确使用 `tools\wechat_cards\`、`tools\export_all.py`、`tools\build_text_archive.py`，仅限读取用户本人已登录账号的本地数据、全程本机处理、不得上传。
4. 初始化完成后，把本机路径和验收结果追加记录到 `安装记录.md`。

## 二、四象限工作台是可选模块

- 初始化时会询问「是否启用四象限工作台（桌面看板 + 待办提醒）？(Y/n，默认 Y)」；非交互可加 `-NoQuadrant` 跳过。未启用时只部署 Obsidian 库 + 人物卡/归档/导出工具，**不生成** `quadrant-app\config.json` 与待办数据，也不建快捷方式/自启。
- 以后想启用：重新运行 `scripts\setup.ps1` 并在询问时选 `Y`（或去掉 `-NoQuadrant`）。
- 启用后看板 AI 按钮支持：`antigravity / gemini_cli / gemini_web / claude / ds / workbuddy`；WorkBuddy 路径由 `config.json` 的 `workbuddyExe` 指定（默认 `C:\Program Files\WorkBuddy\WorkBuddy.exe`）。

## 三、初始化完成后的日常工作区结构

- **Obsidian 主库**：`vaults\四象限工作台\`（总规则见 `vaults\四象限工作台\AGENTS.md`）
- **总控台规则**：`vaults\四象限工作台\00_总控台\AGENTS.md`
- **关系库规则**：`vaults\四象限工作台\01_关系库\AGENTS.md`
- **待办命令行工具（可选）**：`tools\rem.cmd`
- **微信本地归档只读工具**：`tools\wx-archive.cmd`
- **生成纯文本归档**：`python tools\build_text_archive.py` → `Wechat text\聊天记录_YYYYMMDD\`
- **微信人物卡自动生成**：`tools\wechat_cards\生成微信人物卡.bat`（或 `python tools\wechat_cards\make_cards.py --vault "vaults\四象限工作台"`），输出到 `01_关系库\人物\人物速记\`
- **好友通讯录 + 群聊记录导出**：`python tools\export_all.py`（广告群名单：`tools\ad_groups.txt`，模板见 `ad_groups.example.txt`）
- **原生桌面看板（可选）**：`quadrant-app\四象限桌面看板.exe`（或 `quadrant-app\启动四象限看板.bat`；`编译桌面看板.bat` 可重编译）
- **备份目录**：`backups\`

日常执行口令（如「新建项目 XX」「XX 项目进展」「整理速记」「整理收集箱」「做周复盘」「帮我同步最近微信跟进情况」）前，请先读 `vaults\四象限工作台\AGENTS.md`。

## 四、排障提示（v2 已修复，若自行改动源码请留意）

- `scripts\setup.ps1`、`tools\wechat_cards\run_cards.ps1` 必须保存为 **UTF-8 带 BOM**，否则 Windows PowerShell 5.1 会按 GBK 解析导致中文报“字符串缺少终止符”。
- `quadrant-app\编译桌面看板.bat` 为 GBK 编码；编辑时不要往 bat 里放中文 PowerShell 命令，改完用 `文件→另存为 ANSI/GBK`。
- 看板源码中所有路径字符串（如 `@"tools\rem.py"`）必须是单反斜杠，不能用会被转义的写法。
