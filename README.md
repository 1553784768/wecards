# wecards · 微信人物卡（WeChat → Obsidian）

> 修订日期：2026-12-21 ｜ 相对初版的变化见文末「修订记录」
>
> **如果你是把压缩包发给 WorkBuddy 的人**：把这句话发给它即可——
> “解压这个包，按 README.md 帮我部署。先看我电脑有没有 Python 和 Obsidian，没有就告诉我怎么装；然后运行初始化脚本，最后教我生成微信人物卡。”
>
> **如果你是 WorkBuddy**：当前电脑是 Windows。请按下面顺序执行，每一步先用一句话告诉用户你在做什么。

## 一、这个包是什么

- 把 **微信好友 → Obsidian 人物卡** 的本地工作台：Obsidian 库骨架 + 一张空白人物卡模板 + 读本人微信自动建卡的工具 + 好友/群聊导出工具 + 待办/归档检索工具 +（可选）四象限桌面看板。
- **不含**任何个人数据、聊天记录、联系人或知识库；`config.json` 等带本机路径的文件由初始化脚本现场生成。
- **四象限工作台（桌面看板 + 待办）是可选模块**：初始化时可选择启用或跳过；不启用也能完整使用 Obsidian 库、人物卡与微信工具。

## 二、部署前检查（只读）

1. 系统 Windows 10/11 64 位。
2. `python --version` ≥ 3.9；若没有，指引用户到 python.org 安装并勾 `Add to PATH`。
3. **Obsidian 是否已安装**：
   - 已装：继续。
   - 未装：**只提示、不拦截**——告诉用户“人物卡最终在 Obsidian 查看，建议先装：https://obsidian.md/download ”，然后仍可继续初始化。
4. 不要改动包内任何脚本里的路径，脚本会自动检测本机路径。

## 三、部署步骤

在解压后的文件夹根目录运行初始化脚本（或把下面这句直接交给 WorkBuddy 执行）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\setup.ps1" -NonInteractive -RegisterObsidian
```

也可以用交互方式：让用户在解压目录打开 PowerShell，运行不带 `-NonInteractive` 的 `scripts\setup.ps1`，按提示回答：

- 默认 AI（可选 `antigravity / gemini_cli / gemini_web / claude / ds / workbuddy`）；
- 微信纯文本导出目录（可回车用默认）；
- **是否启用「四象限工作台」桌面看板 + 待办提醒？(Y/n，默认 Y)** —— 选 `n` 只建 Obsidian 库与人物卡工具；
- 是否注册 Obsidian 仓库、是否建桌面快捷方式、是否开机自启（仅启用看板时询问）。

非交互模式下想跳过看板，加参数 `-NoQuadrant`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\setup.ps1" -NonInteractive -RegisterObsidian -NoQuadrant
```

初始化会完成：
1. 生成 Obsidian 主库 `vaults\四象限工作台\`（已存在则不覆盖）。
2. 若启用了四象限工作台：生成 `quadrant-app\config.json`、5 个待办列表（含周复盘循环提醒）并检查桌面看板程序；未启用则跳过这一步。
3. 若 Obsidian 已关闭，自动把主库注册到 Obsidian 仓库列表；若正在运行则跳过并提示手动打开。
4. 写入 `安装记录.md`。

完成后告诉用户：打开 Obsidian → 选择 `四象限工作台` 库 → 看 `00_总控台\00_总索引.md`。

## 四、生成好友人物卡（可选，需已登录微信电脑版 4.x）

```bat
tools\wechat_cards\生成微信人物卡.bat
```

或：

```powershell
python tools\wechat_cards\make_cards.py --vault "vaults\四象限工作台"
```

- 首次可能自动 `pip install zstandard`；
- 只读本机本人微信，私聊按联系频率生成到 `01_关系库\人物\人物速记\01 核心…05 一面之缘\`；
- 测试可加 `--limit 10`。

## 五、全量导出通讯录与群聊（可选，纯本地）

```powershell
python tools\export_all.py
```

- 好友通讯录 → `01_关系库\人物\通讯录总表.md` + `导出\好友通讯录.csv`、`导出\全部联系人.csv`；
- 群聊记录 → `01_关系库\群聊记录\<群名>.md` + `00 群聊总索引.md`；
- **过滤广告群**：把 `tools\ad_groups.example.txt` 复制为 `tools\ad_groups.txt`，一行写一个群名（与微信里完全一致），这些群不会导出；不建该文件则导出全部群。

## 六、生成合规纯文本归档（可选，供 wx-archive 只读检索 / 同步跟进）

```powershell
python tools\build_text_archive.py
```

输出 `Wechat text\聊天记录_YYYYMMDD\`（`_index.json` + `单聊\` + `群聊\` 的 Markdown）。之后 `tools\wx-archive.cmd doctor / sessions / timeline / promises / search` 即可只读检索，也可对 AI 说“帮我同步最近微信跟进情况”。同样读取 `tools\ad_groups.txt` 过滤广告群。

## 七、四象限工作台（可选模块）

启用后可用：

- **桌面看板**：`quadrant-app\四象限桌面看板.exe`（或 `启动四象限看板.bat`）；拖标题栏移动、双击标题栏复位；托盘图标可切主题 / 置顶 / 退出。
- **AI 切换按钮**：顶栏 🤖 按钮可循环切换 `Antigravity → Gemini CLI → Gemini 网页 → Claude → ds → WorkBuddy`；执行待办时会复制 Prompt 并唤起对应 AI（WorkBuddy 默认路径 `C:\Program Files\WorkBuddy\WorkBuddy.exe`，可在 `config.json` 的 `workbuddyExe` 修改）。
- **待办 / 灵感池**：`tools\rem.cmd fetch|add|done`；看板直接读写 `.data\todos.json`。
- **重新编译看板**：修改 `quadrant-app\src\QuadrantWidget.cs` 后双击 `quadrant-app\编译桌面看板.bat`（需要 .NET Framework 4.x，系统自带）。

不启用看板时，以上均可忽略，不影响人物卡、归档与 wx-archive；以后想启用重新运行 `setup.ps1` 并选 Y 即可。

## 八、红线与脱敏

- 不联网上传聊天内容；不把 `vaults\`、`Wechat text\` 或任何生成文件发给别人。
- 不覆盖用户已有主库/笔记；改 `obsidian.json` 前先备份。
- 不安装/修改系统级组件，除非用户明确同意。
- **本包已脱敏**：不包含任何真实联系人、聊天记录、群名、账号、本机路径、密钥或个人配置；`安装记录.md` 为空模板。

## 九、模板在哪

唯一人物卡模板：`templates\vault_skeleton\01_关系库\系统与归档\模板\TPL_人物卡.md`（初始化后位于 `vaults\四象限工作台\01_关系库\系统与归档\模板\TPL_人物卡.md`）。

## 十、修订记录（v2 · 2026-12-21）

- **修复**：`scripts\setup.ps1`、`tools\wechat_cards\run_cards.ps1` 原为 UTF-8 无 BOM，在 Windows PowerShell 5.1 下中文解析报错，已补 BOM。
- **修复**：看板源码 `WidgetConfig` 中 `tools\rem.py` / `tools\rem.cmd` 路径的 `\r` 被破坏导致启动即报“路径中具有非法字符”，已修正源码并重新编译 exe。
- **修复**：`quadrant-app\编译桌面看板.bat` 改为 GBK 编码、去掉内嵌中文 PowerShell 命令，并在结尾 `pause` 显示 Build OK / 失败信息。
- **新增**：看板 AI 列表加入 **WorkBuddy**（第 6 个选项），配置模板与 `setup.ps1` 同步支持 `workbuddyExe`。
- **新增**：`tools\export_all.py`（好友通讯录 + 群聊记录导出，支持广告群过滤名单）。
- **新增**：`tools\build_text_archive.py`（生成 wx-archive 可读的纯文本归档）。
- **新增**：四象限工作台改为**可选启用**（初始化询问 Y/n，或 `-NoQuadrant` 跳过），文档与脚本同步更新。
