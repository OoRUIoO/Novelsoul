<div align="center">

# 书魂 · Novelsoul

**简体中文** | [日本語](README.ja.md) | [English](README.en.md)

[![Latest Release](https://img.shields.io/github/v/release/OoRUIoO/Novelsoul?label=Download&color=2ea043)](https://github.com/OoRUIoO/Novelsoul/releases/latest)
[![Release Build](https://img.shields.io/github/actions/workflow/status/OoRUIoO/Novelsoul/release.yml?label=Release%20CI)](https://github.com/OoRUIoO/Novelsoul/actions/workflows/release.yml)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6)]()
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**本地优先（Local-First）的 Windows 长篇小说创作与世界观设定工作室**  
`.NET 10` + `WPF` 原生构建 · **零第三方 NuGet 依赖** · 支持离线纯写作与本地 Ollama AI 辅助 · 内置简中 / 日语 / 英语三语界面

</div>

---

## 📥 下载与运行（普通创作者推荐 · 免安装开箱即用）

> **无需安装 `.NET` 或任何编程环境！** 请勿点击网页右上角绿色的 `Code` 源码包，直接点击下方绿色便携版链接即可：

### 👉 [**一键直链下载：免安装绿色版 `Novelsoul-win-x64-portable.zip`（Windows 10/11 64位）**](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-portable.zip)

1. **下载**：点击上方直链下载 `Novelsoul-win-x64-portable.zip`（也可前往 [GitHub Releases 版本页](https://github.com/OoRUIoO/Novelsoul/releases/latest) 查看历史版本与 SHA256 校验值）。
2. **解压**：右键解压到桌面或任意普通文件夹（避免解压到需要管理员权限的 `C:\Program Files`）。
3. **运行**：直接双击文件夹里的 **`Novelsoul.exe`** 即可开始写作！
   - 绿色便携包已内置中日双语《三国演义》全功能示范书，您的所有小说与设定自动保存在同级 `Books` 文件夹中，整包拷入 U 盘即可随身带走。
   - **首次运行提示**：因为开源免费软件未购买商业数字签名，Windows 首次打开时可能弹出蓝色 SmartScreen 提示，点击 **「更多信息」→「仍要运行」** 即可。
   - **轻量版可选**：如果您的电脑已安装 `.NET 10 Desktop Runtime`，也可以下载体积更小的 [`Novelsoul-win-x64-light.zip`](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-light.zip)。

---

## 核心设计理念

1. **纯本地隐私与防丢稿保障**：所有章节正文、人物档案、设定集、地图与 AI 会话均以可读 JSON 保存在本机，采用原子落盘与 `.bak` 自动备份机制，无需注册账号，不上传云端。
2. **严格的 AI 辅助边界**：本地 AI 仅负责梳理资料、讨论剧情、生成生图提示词与漫剧分镜脚本，**绝不直接修改作者的章节正文**。所有 AI 提取建议均进入审阅箱，支持逐条「采纳 / 编辑后采纳 / 忽略」及多步撤销回滚。
3. **零外部依赖、轻巧原生**：不引入任何第三方 NuGet 包或重型 WebView 框架，原生 WPF 桌面体验，内置 `zh-CN` / `ja-JP` / `en-US` 实时三语切换。

---

## 核心功能一览

### ✍️ 1. 长篇写作工作台 & TXT 智能导入
- **专注长篇写作**：卷章目录管理、护眼/沉浸主题、自动记忆每本书的窗口状态与阅读位置；支持正文与设定卡片、角色档案的双向原文出处跳转（`Ctrl+Alt+M` / `Ctrl+Alt+C`）。
- **整本 TXT 智能切章导入**：自动探测 `UTF-8 (BOM)`、`UTF-16 LE/BE`、`UTF-8`、`GB18030 (GBK)`、`Shift-JIS` 编码（支持手动切换实时预览），自动清理网文 TXT 中零星 `\0` 空字符并拦截二进制文件；智能识别卷前缀章节、特殊章（序章/楔子/番外/尾声等）及中/日/英文章回标题，支持「新建为新小说」或「追加至当前小说末尾」。

### 🗂️ 2. 设定集（Codex）与花笺灵感卡片
- **多层文件夹与卡片管理**：独立可展开设定集大页面（`CodexWindow`），支持多层嵌套文件夹、卡片网格/列表视图、回收站防误删，以及按书严格隔离。
- **纯灵感花笺便签**：6 款花笺纸色、无 Markdown 干扰、`Ctrl+Shift+M` 随时快记灵感、支持将重要卡片弹出为桌面置顶贴片（`MemoTileWindow`）。
- **7 类原生结构化模板库**：按需一键复制使用，无需外部插件：文字花笺卡、思维导图、关系图、组织架构图、时间线、等级/装备属性表、家族族谱（支持卡片关联跳转）。

### 🕸️ 3. 人物档案与阵营关系图谱
- **角色单源同步**：角色数据与设定集「📁 人物」文件夹保持单一数据源同步，支持阵营色标、标签筛选、别名及外貌/服饰/兵器等扩展属性。
- **可视化关系图谱**：支持有向关系连线、4 类态度分类、3 档关系强度与关系备注；支持画布内直接编辑、节点固定布局持久化与高清 PNG 导出。

### 🗺️ 4. 三级直觉化像素地图制作器
- **三级地图下钻**：支持「**世界 → 地区 → 城市 / 宗门 / 秘境 / 遗迹**」最多三级地图下钻，配备顶部面包屑导航与分层级独立撤销栈。
- **大地图高性能渲染**：画布尺寸上限 `512×512`（262,144 格），内置向后兼容的 RLE 紧凑存储与 `32×32` 分块缓存/视口裁剪渲染；支持道路与水岸 Auto-Tile 自动衔接、原创 16×16 像素地点图标。
- **可分享模板与双向联动**：支持将地图导出/导入为 `.novelsoul-map.json` 模板分享，支持高清 PNG 导出，地图标记可与设定集卡片双向跳转。

### 🏮 5. 内置中日双语全功能旗舰示范书
开箱即内置两本零版权隐患的全模块示范书（可在主窗「更多 → 导入内置示范书」随时重新导入或定位）：
- **《三国演义 · 群雄逐鹿》**（基于明清公有领域罗贯中原著章回白话）
- **『三国志演義 · 群雄割拠』**（基于公有领域原著全新编译的现代日语版）

每本书均完整预置 9 回经典章回、22 位核心人物与 36 条带原文出处的有向关系、3 层嵌套设定集文件夹与全部 7 类结构化模板，以及「汉末十三州 → 荆襄九郡 → 赤壁水陆连环大营」三级像素地图。

### 🤖 6. 本地 Ollama AI 创作助手（可选，完全离线可用）
所有 AI 功能均通过本机 [Ollama](https://ollama.com/) 服务运行，严格按单书隔离上下文（不装 Ollama 亦可 100% 使用全部写作、设定集、关系图与地图功能）：
- **三档硬件自适应预设**：
  | 硬件档位 | 适用配置 | 推荐模型 | 备用轻量模型 | 上下文预算 |
  |---|---|---|---|---|
  | `Light`（轻量档） | 核显 / 4GB 显存 / 纯 CPU | `qwen3:4b` | `qwen3:1.7b` | 4,096 字符 |
  | `Standard`（标准档） | 8GB 显存显卡（推荐） | `qwen3:8b` | `qwen3:4b` | 8,192 字符 |
  | `Enhanced`（增强档） | 16GB+ 显存显卡 | `qwen3:14b` | `qwen3:8b` | 16,384 字符 |
- **章节资料结构化提取与审阅箱**：支持单章提取或按起止章节范围批量梳理（含进度条、暂停/继续、即时取消），自动识别新角色、已有角色增量补充、新人物关系与新设定条目，附带原文出处跳转、非破坏性合并与多步撤销回滚。
- **小说剧情讨论预设**：内置「剧情推演」「人设核对」「伏笔构思」「起名助手」快捷预设，AI 回复可一键归档至任意设定集文件夹。
- **角色 / 场景生图提示词生成器**：从角色档案、三级地图标记、设定卡或正文片段一键生成中文画面描述 + 英文正向/反向提示词（适配 SD / ComfyUI / Midjourney `--ar`）+ 角色一致性锚点，内置 6 种画风与 6 种画幅预设。
- **AI 漫剧分镜脚本工作台**：将章节或选中正文拆解为 9 字段专业分镜（镜号、景别、运镜与转场、画面视觉描述、角色与动作表情、台词、旁白与独白、音效与 BGM、建议时长），支持卡片/表格双视图微调、单镜一键转生图提示词、存入设定集及导出 `.txt` / `.csv`。
- **AI 地图规划、问书（RAG）与设定一致性检查**：程序化地形生成器配合空间规划 JSON 一键生成三级地图；本地「问书（RAG）」结合中文 Bigram BM25 与可选向量检索，流式回答并支持点击证据跳转原文/角色/设定集/地图；支持按章/全书排查设定矛盾并精准定位原文。
- **标准化 AI Skills 与单书训练数据导出**：内置 6 份 `Skills/<id>/SKILL.md` 规范与零依赖混合加载器（`AiSkillRegistry`），并支持将单书已确认数据导出为 ShareGPT / Alpaca JSONL 与 Ollama `Modelfile` 模板（用于 Unsloth / LLaMA-Factory 外部微调与自定义模型导回）。

### 🚀 7. v3.0 进阶能力（第 12–15 阶段）
- **多 AI 接口统一调度**：除本地 Ollama 外，支持 `OpenAI Compatible`、`DeepSeek`、`Gemini API`、`Codex CLI` 与 `Gemini CLI`；本机 API Key 使用 Win32 DPAPI 加密保护（支持环境变量优先），右栏支持预设热切换。
- **长篇结构升级（卷 → 章与章纲节拍板）**：支持分卷增删改移、跨卷拖拽重排、全书/分卷字数统计，以及分屏章纲梗概与剧情节拍板（不修改正文），TXT 导入导出保留分卷结构。
- **查找替换、历史快照与码字统计**：支持仅限正文的防 ReDoS 正则查找/替换与撤销；书架外 `Snapshots/` 历史快照与 LCS 行级左右 Diff；独立正向码字统计、连续天数、目标进度与专注计时器。
- **全局时间轴与角色演化**：时间轴事件、角色状态/阵营与关系阶段演化管理，打通 **时间轴 ↔ 三级地图 ↔ 原文** 三向闭环跳转，并在人物关系图中支持只读剧情进度滑块回放。
- **中日双语技术档案**：完整技术栈与全仓库源码文件职责对照见 [docs/TECHNICAL_ARCHIVE_ZH_JA.md](docs/TECHNICAL_ARCHIVE_ZH_JA.md)。

---

## ⚙️ 本地 AI（Ollama）三步配置

1. 下载并安装 [Ollama](https://ollama.com/)；
2. 在终端拉取适合你显存档位的模型（以 8GB 显存标准档为例）：
   ```powershell
   ollama pull qwen3:8b
   ```
3. 打开书魂，点击右侧 AI 面板的 **「AI 设置」**，点击 **「检测本机硬件并套用推荐档位」** 与 **「测试连接」** 即可开始使用。

---

## 🛠️ 面向开发者：从源码编译与自动化测试

### 环境要求
- Windows 10 / 11（x64）
- [.NET 10 SDK](https://dotnet.microsoft.com/)（含 Windows Desktop Workload）

### 编译与本地打包

```cmd
# 方式一：一键编译、核心自检并发布到 App\Novelsoul.exe
build-and-publish.cmd

# 方式二：打包免安装单文件绿色便携压缩包到 dist\Novelsoul-win-x64-portable.zip
pack-portable.cmd

# 方式三：直接命令行运行
dotnet run --project src/Novelsoul/Novelsoul.csproj -c Release
```

### 仓库结构与自动化测试

```text
├── .github/workflows/release.yml # 打 v* 标签自动测试并发布 GitHub Release 绿色包
├── src/
│   ├── Novelsoul/                # WPF 主程序（零第三方 NuGet 依赖）
│   ├── NovelsoulChecks/          # 纯逻辑核心单元测试（567 项断言）
│   └── NovelsoulWindowChecks/    # WPF 窗口与三语 UI 自动化测试（471 项断言）
├── docs/                         # 产品路线图（ROADMAP-v2.md）与各阶段 DSH 任务单
├── Skills/                       # 6 份标准化 AI Skill 定义（发布时同步至 App\Skills\）
├── NovelsoulSamples/             # 原创示例备份包（《灰潮纪行》《雨夜档案室》）
├── build-and-publish.cmd         # 一键构建、自检与发布脚本
└── pack-portable.cmd             # 一键打包免安装单文件绿色便携 ZIP
```

```powershell
dotnet build src/NovelsoulChecks/NovelsoulChecks.csproj -c Release
src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe

dotnet build src/NovelsoulWindowChecks/NovelsoulWindowChecks.csproj -c Release
src\NovelsoulWindowChecks\bin\Release\net10.0-windows\NovelsoulWindowChecks.exe
```

当前基线：`NovelsoulChecks` **567 PASS / 0 FAIL**，`NovelsoulWindowChecks` **471 PASS / 0 FAIL**。

---

## 数据存储与便携模式

- **绿色便携包**：目录中存在 `portable.mode` 时，直接双击 `Novelsoul.exe` 即可把所有书籍与设定保存在同级 `Books` 目录中。
- **默认系统目录**：无 `portable.mode` 且不带参数时，默认保存至 `%LOCALAPPDATA%\Novelsoul\Books`。
- **自定义数据目录**：支持通过启动参数指定任意书架路径：
  ```cmd
  Novelsoul.exe --data "D:\MyNovels\Books"
  ```

---

## 致谢（Acknowledgments）

本项目在交互设计、工作流与本地模型接入规范上参考了以下优秀开源项目的理念（仅参考设计与工作流，未复制其源码，运行时零第三方依赖）：

- [novelWriter](https://github.com/saga-soft/novelWriter) — 章节组织与交叉引用工作流参考
- [Tiled](https://github.com/mapeditor/tiled) — 地形层、对象层与自定义属性设计参考
- [Nodify](https://github.com/miroiu/nodify) — 节点图交互体验参考
- [Achilng/floral-notepaper](https://github.com/Achilng/floral-notepaper) — 桌面置顶贴片与随手记交互灵感参考
- [Ollama](https://github.com/ollama/ollama) — 本地大语言模型流式接口与结构化输出协议
- [instructor](https://github.com/567-labs/instructor) / [SillyTavern](https://github.com/SillyTavern/SillyTavern) / [graphiti](https://github.com/getzep/graphiti) — 结构化校验重试、关键词上下文预算与时序事实基线设计思路参考
- [LLaMA-Factory](https://github.com/hiyouga/LLaMA-Factory) / [Unsloth](https://github.com/unslothai/unsloth) — ShareGPT / Alpaca JSONL 训练数据格式规范参考

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源，可自由使用、修改与分发。
