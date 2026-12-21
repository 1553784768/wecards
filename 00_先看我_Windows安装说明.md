# 微信人物卡 · Windows 便携复刻包 v2

> 一套在 **Windows 10 / 11** 上开箱即用的 **「微信人物卡（Obsidian）+ 待办/聊天归档/导出工具 +（可选）四象限桌面看板」** 个人工作台。
> 包里**只有一张空白人物卡模板**，不含任何人的聊天记录、联系人、群名或知识库；路径全动态，解压到任意盘符/文件夹即可初始化。
>
> **四象限工作台（桌面看板 + 待办）是可选模块**：初始化时问“是否启用”，选 `n`（或用 `-NoQuadrant`）就只建 Obsidian 库和人物卡/归档工具，之后再想启用重跑一次初始化选 `Y` 即可。

---

## 一、包里有什么

```text
微信人物卡_复刻包/
├── 00_先看我_Windows安装说明.md   ← 本说明
├── README.md                     ← 给 WorkBuddy / AI 的部署说明（v2 修订记录在文末）
├── AGENTS.md                     ← 给 AI 读的安装与协作入口
├── 安装记录.md                   ← 空模板，初始化后写入本机记录
├── quadrant-app/                 ← 【可选】原生 Windows 四象限桌面看板（源码 + 已编译 exe，可重编译）
├── tools/
│   ├── rem.py / rem.cmd          ← 【可选】四象限待办 CLI（看板读写用）
│   ├── wx_archive.py / wx-archive.cmd ← 微信纯文本归档只读检索
│   ├── build_text_archive.py     ← 生成 wx-archive 可读的纯文本归档（单聊+群聊）
│   ├── export_all.py             ← 导出全部好友通讯录 + 群聊记录到 Obsidian
│   ├── ad_groups.example.txt     ← 广告群过滤名单示例（复制为 ad_groups.txt 使用）
│   └── wechat_cards/             ← 读本人微信 → 自动生成人物卡到 Obsidian
│       ├── 生成微信人物卡.bat
│       ├── make_cards.py
│       ├── wxread.py 等读取脚本（纯本地）
│       └── 使用说明.md
└── templates/vault_skeleton/     ← 干净的 Obsidian 单库骨架
    ├── 00_总控台/                ← 索引、速记、复盘、口令卡
    ├── 01_关系库/                ← 行动总台、收集箱、微信导入、人物库
    │   ├── 人物/人物库.base
    │   └── 系统与归档/模板/TPL_人物卡.md  ← 唯一的人物卡模板
    └── 02_专题库/
```

**不含**：任何真实联系人/聊天记录、群名、个人资料、本机配置、密钥或课程/知识库资料。

---

## 二、新电脑需要准备什么

- **Windows 10 / 11（64 位）**
- **Python 3.9+**（安装时勾选 `Add python.exe to PATH`；`wechat_cards` 首次运行若缺 `zstandard` 会自动 pip 安装）
- **Obsidian 1.9+**（免费，https://obsidian.md/download ）——好友信息最终就存在 Obsidian 的库里（`vaults\四象限工作台\01_关系库\人物\`）。
  - 初始化脚本会检测本机 Obsidian：**没装只提示、不拦截**，仍会生成主库；装好 Obsidian 后再打开即可。
- **可选**：微信电脑版 4.x（仅自动生成人物卡/导出通讯录时需要，且须已登录本人账号）；Node.js 20+（仅 Gemini CLI 需要）；.NET Framework 4.x（系统自带，仅重编译看板时需要）。

---

## 三、部署步骤（约 2 分钟）

1. 解压到一个固定目录（如 `D:\微信人物卡`，不要放桌面或临时目录）。
2. 在本文件夹的地址栏输入 `powershell` 回车（或在解压目录右键「在终端中打开」），先运行下面这行，再按提示回答；也可以直接把解压后的文件夹交给 WorkBuddy 让它照着 README 跑：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\setup.ps1"
   ```
   按提示回答（直接回车用默认值）：
   - 默认 AI：`antigravity / gemini_cli / gemini_web / claude / ds / workbuddy`；
   - 微信纯文本导出目录（回车用默认）；
   - **是否启用「四象限工作台」桌面看板 + 待办提醒？(Y/n，默认 Y)** ← 只想要人物卡/归档就选 `n`；
   - 是否注册 Obsidian 仓库（建议先退出 Obsidian）、是否建桌面快捷方式、是否开机自启。
3. 脚本会：检测 Python / Obsidian / AI 客户端；生成主库 `vaults\四象限工作台\`（已存在则不覆盖）；启用了四象限工作台时写入看板配置与 5 个待办列表；可把主库注册进 Obsidian 仓库列表。
4. 打开 Obsidian，进入 `四象限工作台` 库，先看 `00_总控台\00_总索引.md`。
5. （可选）自动生成人物卡：打开并登录微信电脑版后，双击 `tools\wechat_cards\生成微信人物卡.bat`。

> 也可以把解压后的文件夹交给 AI（WorkBuddy / Claude Code / Gemini CLI 等），说“读 README.md / AGENTS.md 按步骤初始化”。
> 非交互跳过看板：`powershell -NoProfile -ExecutionPolicy Bypass -File ".\scripts\setup.ps1" -NonInteractive -RegisterObsidian -NoQuadrant`

---

## 四、好友信息怎么进 Obsidian

### 方式 1：自动生成人物卡（推荐先跑一次打底）
- 双击 `tools\wechat_cards\生成微信人物卡.bat`（或 `python tools\wechat_cards\make_cards.py --vault "vaults\四象限工作台"`）。
- 脚本只读**本机已登录的本人微信**私聊记录，按联系频率分 5 档写入：
  `vaults\四象限工作台\01_关系库\人物\人物速记\01 核心（1000+）/ … 05 一面之缘（1-9）/`
- 每张卡：一句话、识人（社交/能动性/类型）、是谁、最近聊过什么、喜好习惯、下次开口、注意。
- 详细用法和参数见 `tools\wechat_cards\使用说明.md`。

### 方式 2：全量导出通讯录 + 群聊记录（可选）
- 运行 `python tools\export_all.py`：
  - 好友通讯录 → `01_关系库\人物\通讯录总表.md` + `导出\好友通讯录.csv`、`导出\全部联系人.csv`；
  - 群聊记录 → `01_关系库\群聊记录\<群名>.md` + `00 群聊总索引.md`（按天分段、标记发言人）。
- 想过滤广告/福利群：把 `tools\ad_groups.example.txt` 复制为 `tools\ad_groups.txt`，一行写一个群名；不建则导出全部群。

### 方式 3：生成纯文本归档，供 wx-archive 只读检索
- 运行 `python tools\build_text_archive.py` → 输出 `Wechat text\聊天记录_YYYYMMDD\`（`_index.json` + `单聊\` + `群聊\`）。
- 之后 `tools\wx-archive.cmd doctor / sessions / timeline <名字> / promises / search <关键词>` 只读检索；对 AI 说“帮我同步最近微信跟进情况”即可更新行动总台与人物卡（写文件前会先列清单确认）。

### 方式 4：手动 / 让 AI 帮你建
- 把聊天复制到 `vaults\四象限工作台\01_关系库\微信导入\`，或直接在 Obsidian 里按模板新建。
- 人物卡模板：`01_关系库\系统与归档\模板\TPL_人物卡.md`（麦凯 66 画像 + 识人与摩擦诊断 + 互动时间线）。
- `01_关系库\人物\人物库.base` 会把 `人物/` 下所有卡片汇总成表格（Obsidian 自带 Bases 插件，已开启）。

---

## 五、隐私与合规

- `wechat_cards`、`export_all`、`build_text_archive` 与 `wx-archive` 均**纯本机运行，不联网、不上传**，仅读取当前电脑上本人已登录账号的数据。
- `wx-archive` 本身只读纯文本归档/导入/截图档案，不读微信数据库、不读进程内存。
- 聊天里出现的密码、验证码、银行卡号、支付口令不写入笔记。
- 生成的卡片/记录只存在你自己的 Obsidian 库里；请不要把 `vaults\`、`Wechat text\` 目录发给别人。

---

## 六、日常使用

- **四象限看板（启用后）**：`quadrant-app\四象限桌面看板.exe`；拖标题栏移动、双击复位，托盘图标可切主题/置顶；顶栏 🤖 按钮循环切换 AI：`Antigravity → Gemini CLI → Gemini 网页 → Claude → ds → WorkBuddy`；`quadrant-app\编译桌面看板.bat` 可重编译。
- **口令卡**：`00_总控台\00_口令卡.md`（新建项目、整理速记、整理收集箱、做周复盘、生成微信人物卡等）。
- **待办（启用后）**：`tools\rem.cmd fetch|add|done`；**聊天检索**：`tools\wx-archive.cmd timeline <名字>`。
- **重新导出**：微信有新消息后，重跑 `生成微信人物卡.bat` / `export_all.py` / `build_text_archive.py` 即可（会覆盖同名产物，人物卡里手填的其他内容不受影响）。
