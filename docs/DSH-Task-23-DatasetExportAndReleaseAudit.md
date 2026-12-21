# 书魂 · DSH 任务 23（第十一阶段）：单书训练数据导出 / 自定义模型支持 + 免费公开发布前全量体检

> 阶段定位：`docs/ROADMAP-v2.md` 第十一阶段收官任务，承接 `DSH-Task-22.5`（AI Skill 标准化与小模型稳定性增强），完成单书微调数据集导出、Ollama 自定义模型引导，以及免费公开发布前的全量合规与体验体检。

---

## 1. 参考项目与许可核对（依据 `AGENTS.md`）

| 参考项目 | 许可证 | 采用范围（零代码 / 零 Python / 零 NuGet 引入） | 书魂差异适配 |
|---|---|---|---|
| [hiyouga/LLaMA-Factory](https://github.com/hiyouga/LLaMA-Factory) | Apache-2.0 | **仅对齐数据格式规范**：ShareGPT (`conversations`: `system`/`human`/`gpt`) 与 Alpaca (`instruction`/`input`/`output`/`system`) JSONL 键名与逐行 JSON 结构 | 纯 C#（`System.Text.Json`）在本地只读导出，不引入 Python/训练框架；`system` 字段统一复用 `AiSkillRegistry` |
| [unslothai/unsloth](https://github.com/unslothai/unsloth) | Apache-2.0 | **仅对齐微调工作流**：导出单书 ShareGPT/Alpaca JSONL → 外部 Colab/本地 LoRA 微调 → 导出 GGUF → 导入 Ollama | 不在书魂本体内运行训练或打包权重；提供离线 4 步指引与一键生成 `Modelfile` |
| [ollama/ollama](https://github.com/ollama/ollama) | MIT | **对齐 `Modelfile` 语法与命令**：`FROM`、`PARAMETER temperature`、`PARAMETER num_ctx`、`SYSTEM` 及 `ollama create <name> -f Modelfile` | 温度参数限制在安全区间 `[0.0, 0.6]`，引导用户在 `AiSettingsDialog` 选用自建模型 |

---

## 2. 单书训练数据导出器设计（`AiDatasetExporter.cs`）

- **工程定位**：纯 C# 零 WPF 依赖，加入 `NovelsoulChecks.csproj`。
- **导出格式**：
  1. **ShareGPT JSONL**：每行一条 `{"conversations":[{"from":"system","value":"..."},{"from":"human","value":"..."},{"from":"gpt","value":"..."}]}`
  2. **Alpaca JSONL**：每行一条 `{"instruction":"...","input":"...","output":"...","system":"..."}`
- **系统提示词统一复用 `AiSkillRegistry`**：
  - 角色档案、人物关系、设定集条目 → `ask-book-rag`
  - 已归档漫剧分镜 → `comic-storyboard`
  - 已归档生图提示词 → `image-prompt`
  - 章节-资料溯源 → `lore-extract`
- **5 类单书数据源与安全过滤**：
  1. **角色档案（`Characters`）**：从当前书 `CharacterModel.Characters(book)` 提取有效非空属性与章节出处，生成带 `[1]` 引用的纯文本问答。
  2. **人物关系（`Relations`）**：提取当前书内角色之间的有向关系（起点、关系名、终点、类别、强度、备注），绝不跨书引用。
  3. **设定集条目（`Codex`）**：仅读取 `MemoModel.Active(book)`（自动排除 `Deleted == true` 回收站条目与空内容），排除视觉/分镜类条目，提取纯文本正文与结构化摘要。
  4. **漫剧分镜与生图提示词（`VisualAndStoryboard`）**：从 `MemoModel.Active(book)` 识别「视觉与改编」目录或分镜 `StatTable`/生图提示词卡片，还原为符合 `comic-storyboard` / `image-prompt` 规范的输出样本。
  5. **章节-资料溯源（`Provenance`）**：仅采集拥有当前书有效章节 `KbSource` / `MemoSource` 的角色与设定条目，按章节聚合生成 `lore-extract` 4 数组 JSON 样本。
- **工程红线**：
  - 严格只读，**绝不修改 `Book.Entries` 或原书 `.json`**；
  - 去除 Markdown 装饰符（`# `、`**`、`__`、`` ` ``、```` ``` ````、`> `、`---`），保持干净纯文本；
  - 0 样本时禁止写出空文件，返回可读提示；
  - 支持生成 `Modelfile` 模板与 `ollama create <自定义名> -f Modelfile` 命令（清洗非法模型名）。

---

## 3. 导出预览与自定义模型引导 UI（`AiDatasetExportWindow.cs`）

- **入口位置**：
  1. 主窗口「更多」菜单 →「导出训练数据集 / 自定义模型…」；
  2. `AiSettingsDialog` 内「导出训练数据集 / 自定义模型…」按钮。
- **核心交互**：
  - ShareGPT / Alpaca 格式单选与 5 类数据源勾选框；
  - 实时单类/总样本计数统计与前 5 条样本只读预览；
  - 「同时生成 Ollama Modelfile 模板」选项（基座模型、自定义模型名、GGUF 路径占位符、实时 `ollama create` 命令与复制按钮）；
  - 4 步离线微调指引；
  - 空书或 0 有效样本时禁用导出按钮并友好提示；
  - 切书、删书、恢复、关窗时自动关闭并清理。

---

## 4. 免费公开发布前全量体检清单与核查结论

| 检查类别 | 检查项 | 核查结果与落实措施 | 状态 |
|---|---|---|---|
| **依赖与许可** | `.csproj` 第三方 NuGet 依赖 | `Novelsoul.csproj`、`NovelsoulChecks.csproj`、`NovelsoulWindowChecks.csproj` 均零 `<PackageReference>`，纯 .NET 10 + WPF 原生实现 | ✅ 已核查 |
| **依赖与许可** | 开源协议与字体资源 | 根目录 `LICENSE` 为 MIT License；代码仅引用 Windows 系统自带字体（`Microsoft YaHei UI`、`Consolas`），未打包第三方字体文件 | ✅ 已核查 |
| **素材与内容** | 像素图标 / 地图 / 示范书 / Skills | 像素地形与 16×16 地点图标全部为 C# 代码生成；中日《三国演义》示范书基于明清公有领域原著与全新现代日语编译；`Skills/` 6 份 `SKILL.md` 均为自研；软件本体不含任何 `.gguf`/`.onnx`/`.safetensors`/`.bin` 大模型权重 | ✅ 已核查 |
| **参考记录** | `AGENTS.md` 与各阶段任务单 | `AGENTS.md` 与 `DSH-Task-13` ~ `DSH-Task-23` 均完整记录参考仓库、许可与适配差异 | ✅ 已核查 |
| **存储与容错** | 默认/便携路径与只读目录提示 | 保留 `%LOCALAPPDATA%\Novelsoul\Books`、便携 `portable.mode`（不可写时回退默认目录）与 `--data`；新增 `BookStore.TryCheckWritable` 在启动阶段对不可写目录给出三语友好错误提示 | ✅ 已落实 |
| **离线体验** | 无 Ollama 环境零报错 | 纯写作、TXT 导入、设定集、关系图、三级地图与训练数据导出均不依赖 Ollama 在线即可完成 | ✅ 已核查 |
| **三语本地化** | 中/英/日词条完整性 | 新增 `Strings.Task23.cs` 并通过全量词条非空、去重与占位符一致性检查 | ✅ 已落实 |
| **发布与文档** | 发布脚本、便携包与 README | `build-and-publish.cmd`、`pack-portable.cmd`、`.github/workflows/release.yml` 同步打包 `Skills\` 与 `LICENSE` 并剥离 `.pdb`；更新 `PORTABLE-QUICKSTART.txt` 与中/英/日三语 `README` | ✅ 已落实 |

---

## 5. 验收测试清单

- `Task23CoreChecks`（`NovelsoulChecks`）：
  1. ShareGPT JSONL 与 Alpaca JSONL 逐行 JSON 解析、必填键与无 Markdown 装饰符验证；
  2. `system` 提示词复用 `AiSkillRegistry`（含外部 `SkillsRootDir` 覆写验证）；
  3. 5 类数据源开关独立生效与全关 0 样本验证；
  4. 跨书严格隔离、导出前后原书 JSON 与 `Book.Entries` 零变化；
  5. 排除 `memo.Deleted` 回收站条目与空内容；空书/0 样本禁止写出空文件；
  6. `Modelfile` 语法、`ollama create` 命令与非法模型名清洗；
  7. `BookStore.TryCheckWritable` 只读/不可写路径友好报错；
  8. 3 个 `.csproj` 零 `<PackageReference>` 与三语词条完整性硬断言。
- `Task23WindowChecks`（`NovelsoulWindowChecks`）：
  1. 通过主窗「更多」菜单与 `AiSettingsDialog` 打开 `AiDatasetExportWindow`；
  2. 切换格式与数据源勾选框验证实时计数与预览更新；
  3. 导出 JSONL + `Modelfile` 到隔离临时目录并核验文件；
  4. 空书保护（导出按钮禁用 + 空样本提示）；
  5. 三语切换无 `MissingKeys`；切书/删书/关窗正确清理。
