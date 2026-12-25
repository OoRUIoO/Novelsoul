# 书魂（Novelsoul）中日双语技术档案
# 書魂（Novelsoul）日中バイリンガル技術アーカイブ

> **版本 / バージョン**：`v3.0.0`（Phases 1–15 / 第 1〜15 段階 完了）  
> **更新日期 / 更新日**：2026-12-25  
> **开源协议 / ライセンス**：MIT License  
> **目标平台 / 対象プラットフォーム**：Windows 10 / 11 (x64)

---

## 1. 项目总览与工程指标 / プロジェクト概要・規模

### 简体中文
**书魂（Novelsoul）** 是一款面向长篇小说创作者的 Windows **本地优先（Local-First）** 一体化创作工作台，基于 `C#` / `.NET 10` / 原生 `WPF` 构建，坚持 **零第三方 NuGet 依赖**，内置简体中文（`zh-CN`）、日语（`ja-JP`）、英语（`en-US`）实时三语切换。

#### 五大工程红线
1. **AI 绝不直接修改正文**：AI 仅做资料提取、剧情讨论、矛盾检查、生图提示词、分镜脚本与地图规划；任何写入必须经由审阅箱或预览确认并支持撤销。
2. **严格按书隔离与单源真相（Single Source of Truth）**：每本书使用独立 GUID；角色卡、设定集、关系图、地图、RAG 索引与 AI 会话严禁跨书串数据，同一份数据仅存一处（如角色数据与设定集「人物」文件夹实时投影同步）。
3. **纯本地优先、零强绑云端**：所有核心写作、设定、地图与关系图功能完全离线可用；本地 Ollama 默认走 `127.0.0.1`，云端 API / CLI 为可选扩展且需一次性隐私确认。
4. **原生轻巧、零外部依赖**：主程序与测试工程均无任何第三方 NuGet 包，不引入 Electron / WebView2 等重型框架，设定集不做 Markdown 渲染膨胀。
5. **数据安全与永久向后兼容**：`.tmp` 写入 → 原子 `File.Replace` → `.bak` 自动备份；新增字段均使用 `JsonIgnoreCondition.WhenWritingNull`，只读打开旧书绝不擅自改写。

### 日本語
**書魂（Novelsoul）** は、長編小説の執筆者を対象とした Windows 向け **ローカルファースト（Local-First）** 統合執筆ワークベンチです。`C#` / `.NET 10` / ネイティブ `WPF` で構築されており、**外部 NuGet 依存ゼロ**を維持しつつ、簡体字中国語（`zh-CN`）・日本語（`ja-JP`）・英語（`en-US`）のリアルタイム 3 言語切替に対応しています。

#### 5 つの設計原則
1. **AI は本文を絶対に直接書き換えない**：AI は設定抽出・プロット相談・矛盾検査・画像プロンプト・コンテ・マップ計画に特化し、書き込みは必ずレビュー／プレビュー確認と Undo を経由します。
2. **作品ごとの完全分離とシングルソース（Single Source of Truth）**：作品ごとに独立した GUID を持ち、キャラ・設定・相関図・マップ・RAG・AI セッションが混在しません。同一データは 1 箇所のみに保存し、UI 間は投影同期します。
3. **ローカルファースト・クラウド非依存**：執筆・設定・マップ・相関図は完全オフラインで利用可能。ローカル Ollama は `127.0.0.1` のみで動作し、外部 API / CLI は任意の拡張機能（初回プライバシー確認あり）として提供します。
4. **軽量ネイティブ・外部依存ゼロ**：全プロジェクトでサードパーティ NuGet パッケージ不使用。Electron / WebView2 を使わず、ネイティブ WPF の高速な操作感を実現しています。
5. **データ保護と後方互換性**：`.tmp` 書き込み → アトミック `File.Replace` → `.bak` バックアップを採用。新規項目は `WhenWritingNull` で拡張し、旧バージョン作品を閲覧だけで書き換えることはありません。

#### 工程规模统计 / プロジェクト規模

| 项目 / プロジェクト | 目标框架 / ターゲット | 文件数 / ファイル数 | 代码行数 / 行数 | 自动化断言 / テスト件数 |
|---|---|---:|---:|---:|
| `src/Novelsoul`（WPF 主程序 / メインアプリ） | `net10.0-windows` | 95 `.cs` + `App.xaml` | 58,246 行 | — |
| `src/NovelsoulChecks`（纯逻辑核心单测 / コア単体テスト） | `net10.0` | 19 `.cs` | 5,755 行 | **567 PASS / 0 FAIL** |
| `src/NovelsoulWindowChecks`（WPF 窗口集成测试 / UI 統合テスト） | `net10.0-windows` | 23 `.cs` | 10,364 行 | **471 PASS / 0 FAIL** |
| **合计 / 合計** | — | **137 `.cs`** | **74,365 行** | **1,038 PASS / 0 FAIL** |

> 注 / 注記：上述行数按 `src/` 下活跃源码统计；`NovelsoulWindowChecks` 全部 471 项断言中，仅剪贴板回归在无交互剪贴板会话下标记 `ENV-SKIP`，其余退出码为 `0`。

---

## 2. 技术栈与核心底层技术 / 技術スタック・採用技術

| 领域 / 分野 | 使用技术 / 採用技術 | 中文说明 | 日本語説明 |
|---|---|---|---|
| **运行平台与语言 / ランタイム・言語** | `C#`, `.NET 10`, `WPF` (`net10.0-windows`) | 开启 `Nullable` 与 `ImplicitUsings`，纯原生 WPF 代码构建界面与自定义画布（`MapSurface` / `GraphSurface`），零第三方 NuGet。 | `Nullable` / `ImplicitUsings` 有効。外部 NuGet パッケージなしでネイティブ WPF 画面およびカスタム描画キャンバスを構築。 |
| **本地持久化与容错 / ローカル永続化** | `System.Text.Json`, 自定义 `JsonConverter`, `File.Replace` | 每本书一个 JSON；写入先写 `.tmp` 再原子替换并留 `.bak`；短暂文件锁自动重试；`WhenWritingNull` 保证旧书零破坏；`BookStore.TryCheckWritable` 启动只读目录检测。 | 1 作品 1 JSON。`.tmp` → アトミック置換 → `.bak` バックアップとロック再試行で原稿消失を防止。`WhenWritingNull` により旧形式との互換性を維持。 |
| **安全与密钥保护 / セキュリティ** | Win32 `crypt32.dll` P/Invoke **DPAPI** | `SecretProtector` 直接调用系统 DPAPI 加密本机 API Key，绝不写入书籍 `.json`；支持环境变量优先（`OPENAI_API_KEY` / `DEEPSEEK_API_KEY` / `GEMINI_API_KEY`）。 | `SecretProtector` が Win32 DPAPI を P/Invoke で直接呼び出し API キーを暗号化保存（作品 JSON には絶対に含めない）。環境変数優先にも対応。 |
| **多编码文本探测 / 文字コード判定** | `System.Text.Encoding` 严格解码 + 字节启发式 | `TxtBookImporter` 自动探测 `UTF-8 (BOM)`、`UTF-16 LE/BE`、严格 `UTF-8`、`GB18030 (GBK)`、`Shift-JIS`；清理 `\0` 空字符并拦截二进制文件。 | `UTF-8 (BOM)` / `UTF-16` / `UTF-8` / `GB18030` / `Shift-JIS` を自動判別。壊れた `\0` の除去とバイナリ検知に対応。 |
| **像素地图引擎 / ドット絵マップ** | RLE 压缩 (`TerrainPacking`) + `32×32` 分块缓存 + Auto-Tile + 多八度噪声 | 最高 `512×512`（262,144 格）大地图；自定义 `TerrainLayerJsonConverter` 读写 RLE `PackedCells`；视口裁剪分块渲染；`ProceduralMapGenerator` 程序化生成地形。 | 最大 `512×512` マス対応。RLE 圧縮保存、32×32 チャンクキャッシュ描画、道路・水岸 Auto-Tile、マルチオクターブノイズ地形生成を実装。 |
| **关系图布局与导出 / 相関図描画** | 力导向布局 (`ForceLayout`) + `RenderTargetBitmap` | 阵营着色、有向边分类与强度线型、拖拽固定节点（Pin）持久化、视口缩放自适应与高分辨率 PNG 导出（`GraphPngExporter` / `MapPngExporter`）。 | 力学モデル配置、勢力カラー、有向エッジ種別／強度表現、ピン留め座標保存、高解像度 PNG 出力をネイティブ実装。 |
| **本地 RAG 检索 / ローカル検索** | 中文 Bigram **BM25** + 可选 `/api/embed` + **RRF 融合** | `BookRagIndex` 按单书切片（含精确 `StartOffset`/`Length`），结合词法 BM25 与可选向量检索，使用 RRF（Reciprocal Rank Fusion）合并排序；嵌入不可用时平滑降级 BM25。 | 単一作品単位でチャンク化し、Bigram BM25 と任意の Embedding 検索を RRF で統合。埋め込み非対応時は自動で BM25 へフォールバック。 |
| **文本对比与搜索 / 差分・検索** | **LCS** 行级 Diff + 防 ReDoS 正则引擎 | `LineDiffEngine` 为章节快照提供左右并排差异对比；`FindReplaceEngine` 支持正则搜索（`500ms` 超时防 ReDoS、零宽跳过、撤销批次）。 | `LineDiffEngine` による行単位 LCS 差分表示。`FindReplaceEngine` は 500ms タイムアウト付き正規表現と一括置換アンドゥに対応。 |
| **多 AI 提供方调度 / マルチ AI 連携** | `HttpClient` (NDJSON / SSE) + CLI 只读沙箱子进程 | 统一适配 `Ollama`、`OpenAiCompatible`、`DeepSeek`、`GeminiApi`、`CodexCli`、`GeminiCli`；支持流式输出、JSON Schema → `json_object` 降级、校验失败回喂重试与即时取消。 | 6 種のプロバイダを統一アダプタで制御。ストリーミング、構造化 JSON リトライ、CLI 読み取り専用サンドボックス実行・即時プロセス終了に対応。 |
| **AI Skill 混合注册 / スキル管理** | 本地 `SKILL.md` + C# 内置兜底 (`AiSkillRegistry`) | 6 份标准化 `Skills/<id>/SKILL.md` 可选覆写；代码层锁定温度钳位 `[0.0, 0.6]`、JSON Schema 与单书隔离红线。 | `Skills/<id>/SKILL.md` による任意上書きと C# 既定値フォールバックを両立。温度上限や単一作品分離などの安全境界はコード側で強制。 |
| **国际化 / 多言語対応 (i18n)** | `Localization.cs` + 模块化 `Strings.*.cs` | 零外部资源 DLL，按功能拆分 16 个 `Strings.*.cs` 词条文件，支持运行中实时切换简中 / 日 / 英并有 `LocalizationChecks` 自动检测缺键。 | 機能別の 16 ファイル構成で `zh-CN` / `ja-JP` / `en-US` を実行時に即時切替。自動テストで翻訳キー漏れを常時検査。 |
| **测试与 CI/CD / テスト・配布** | 无头核心测试 + STA WPF 窗口测试 + GitHub Actions | `NovelsoulChecks` 脱离 WPF 快速验证纯逻辑；`NovelsoulWindowChecks` 注入 Mock HTTP/CLI 驱动真实窗口；打 `v*` 标签自动发布便携包与轻量包。 | WPF 非依存の単体テストと Mock 注入の UI 統合テストを構築。`v*` タグプッシュでポータブル版／軽量版 ZIP と SHA256 を自動リリース。 |

---

## 3. 九大核心模块演进与实现 / 主要機能モジュール一覧

| 阶段 / フェーズ | 任务单 / タスク | 模块名称 / モジュール | 核心实现 / 主な実装内容 |
|---|---|---|---|
| **Phase 1 (Day 13)** | `DSH-Task-13` | 像素地图编辑器 / ドット絵マップ | 笔刷、直线、矩形、填充、Auto-Tile、吸管、模板 `.novelsoul-map.json` 导入导出与 PNG 导出。 |
| **Phase 2 (Day 14)** | `DSH-Task-14` | 花笺灵感便签 / 花箋メモ | 6 色纸面风格、无 Markdown 干扰、`Ctrl+Shift+M` 快记与置顶桌面贴片（`MemoTileWindow`）。 |
| **Phase 3 (Day 15)** | `DSH-Task-15` | 工作台联动与状态记忆 / 状態記憶 | 记忆上次打开的书、章、滚动位置、栏宽与字号；正文与资料双向跳转高亮（`Ctrl+Alt+M` / `Ctrl+Alt+C`）。 |
| **Phase 4 (Day 16)** | `DSH-Task-16` | 角色与关系图打磨 / キャラ・相関図 | 阵营色标、关系态度/强度、保存一致性修复、画布内编辑关系与关系图布局稳定性。 |
| **Phase 5 (Task 17)** | `DSH-Task-17` | 设定集与结构模板 / 設定資料集 | `CodexWindow` 多层文件夹、角色单源投影至「人物」文件夹、7 类原生结构模板（思维导图/关系图/组织/时间线/属性表/族谱/文字卡）。 |
| **Phase 6 (Task 18)** | `DSH-Task-18` | 三级地图与大地图优化 / 3 階層マップ | 世界 → 地区 → 城市/宗门/秘境/遗迹三级下钻、面包屑导航、分层撤销栈、`512×512` RLE 存储与分块缓存。 |
| **Phase 7 (Task 19)** | `DSH-Task-19` | AI 基础设施与 TXT 导入 / AI 基盤・TXT | `TxtBookImporter` 多编码切章预览；`OllamaClient` 与硬件三档检测（Light/Standard/Enhanced）、`AiPanel` 右栏对话。 |
| **Phase 8 (Task 20)** | `DSH-Task-20` | AI 资料提取与审阅箱 / 設定抽出 | JSON Schema 提取新角色/补充/关系/设定，`AiReviewWindow` 支持跳回原文、逐条/编辑后/批量采纳与多步回滚，4 类讨论预设。 |
| **Phase 8.5 (Task 20.5)** | `DSH-Task-20.5` | 双语旗舰示范书 / 三国志演義サンプル | `BuiltInShowcaseBooks` 纯逻辑内置《三国演义 · 群雄逐鹿》与『三国志演義 · 群雄割拠』（各 9 章、22 角色、36 关系、7 模板、三级地图）。 |
| **Phase 9 (Task 21)** | `DSH-Task-21` | 生图提示词与漫剧分镜 / 画像・コンテ | `AiImagePromptGenerator`（6 画风 × 6 画幅 + 一致性锚点）与 `AiComicScriptGenerator`（9 字段分镜、双视图微调、CSV/TXT 导出）。 |
| **Phase 10 (Task 22)** | `DSH-Task-22` | AI 地图规划 / 问书 RAG / 一致性检查 | `AiMapPlanner` + `ProceduralMapGenerator`、`BookRagIndex`（BM25+Embedding+RRF）、`AiConsistencyChecker` 矛盾定位与 3 项 UI 修复。 |
| **Phase 10.5 (Task 22.5)** | `DSH-Task-22.5` | 标准化 Skill 与小模型稳定性 | 6 份 `SKILL.md` + `AiSkillRegistry` 混合加载；`GenerateStructuredWithRetryAsync` 校验回喂重试与时序事实基线。 |
| **Phase 11 (Task 23)** | `DSH-Task-23` | 训练数据导出与发布体检 (v2.0 收官) | `AiDatasetExporter` 导出 ShareGPT / Alpaca JSONL 与 `Modelfile`；零依赖/许可/只读目录体检及三语 README 收口。 |
| **Phase 12 (Task 24)** | `DSH-Task-24` | 多 AI 接口统一调度 (v3.0) | `SecretProtector` DPAPI 加密；`AiProviders` 统一支持 Ollama / OpenAI 兼容 / DeepSeek / Gemini API / Codex CLI / Gemini CLI 与预设热切换。 |
| **Phase 13 (Task 25)** | `DSH-Task-25` | 卷 → 章目录与章纲节拍板 | `VolumeOutlineModel` 与 `ChapterOutlinePanel`；分卷 CRUD、跨卷移动、梗概/节拍卡编辑不改写正文、TXT 分卷导入导出。 |
| **Phase 14 (Task 26)** | `DSH-Task-26` | 查找替换 / 历史快照 / 码字统计 | `FindReplaceEngine`（防 ReDoS 正则与撤销）、`ChapterSnapshotStore`（书架外快照与 LCS Diff）、`WritingStatsStore`（正向增量/目标/专注计时）。 |
| **Phase 15 (Task 27)** | `DSH-Task-27` | 全局时间轴与角色演化 (v3.0 收官) | `TimelineEvolutionModel` 与 `TimelineWindow`；时间轴 ↔ 三级地图 ↔ 原文三向闭环跳转；`CharacterGraphWindow` 只读剧情进度滑块回放。 |

---

## 4. 全仓库代码文件逐一作用清单 / 全ソースファイル役割一覧

### 4.1 主程序 `src/Novelsoul/`（95 `.cs` + `App.xaml` + `Novelsoul.csproj`）

#### (A) 启动、框架与主写作工作台 / 起動・基盤・メイン執筆画面

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `Novelsoul.csproj` | 12 | — | .NET 10 WPF 主工程定义，零第三方 NuGet 依赖。 | .NET 10 WPF メインプロジェクト定義（外部 NuGet 依存ゼロ）。 |
| `AssemblyInfo.cs` | 5 | — | WPF 主题资源字典查找特性配置。 | WPF テーマリソース辞書の位置設定。 |
| `App.xaml` | 75 | — | 全局配色、按钮/滚动条/边框样式与资源字典。 | アプリ全体の配色・スタイル・リソース定義。 |
| `App.xaml.cs` | 112 | `App` | 启动入口、解析 `--data` / `portable.mode`、只读目录检测与全局异常兜底。 | 起動処理、`--data` / ポータブルモード判定、書込可否チェック、例外保護。 |
| `LocalizedWindow.cs` | 92 | `LocalizedWindow` | 支持语言实时切换的窗口基类，自动绑定 `Localization.Changed`。 | 言語の即時切替に追従する基底ウィンドウクラス。 |
| `WriterWindow.cs` | 3,952 | `WriterWindow` | 写作主工作台：书架、卷章树、正文编辑器、右栏 Tab（设定集/角色/AI）、工具栏、快捷键与三向跳转返回。 | メイン執筆画面。本棚、巻・章ツリー、本文エディタ、右サイドパネル、ショートカット、各種画面遷移を統合。 |
| `ChapterOutlinePanel.cs` | 289 | `ChapterOutlinePanel` | 分屏章纲与剧情节拍板（编辑章节梗概与 `ChapterBeat`，不改正文）。 | 分割表示の章アウトライン＆ビートボード（本文を汚さず構成を編集）。 |
| `OldDataWindow.cs` | 117 | `OldDataWindow` | 浏览与管理早期版本遗留的旧格式条目。 | 旧バージョンの設定・データを参照・管理するウィンドウ。 |
| `TrashDialogs.cs` | 200 | `DeleteBookDialog`, `TrashWindow` | 软删除书籍确认弹窗与回收站恢复窗口。 | 作品のゴミ箱移動確認および復元ダイアログ。 |

#### (B) 存储、持久化与长篇工具 / ストレージ・永続化・長編執筆支援

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `Storage.cs` | 533 | `TrashEntry`, `ChapterBeat`, `BookVolume`, `Entry`, `Book`, `BookStore` | 书籍单文件核心数据模型与原子持久化（`.tmp`→`File.Replace`→`.bak`）、回收站、只读检查与备份恢复。 | 作品データモデルの中核とアトミック JSON 保存・バックアップ・ゴミ箱管理。 |
| `WorkspaceState.cs` | 184 | `EntryViewState`, `GraphNodeLayout`, `GraphViewState`, `BookViewState`, `WorkspaceState`, `WorkspaceStateStore` | 记忆每本书上次打开的章节、滚动位置、光标、栏宽/折叠状态与关系图节点固定坐标。 | 作品ごとの閲覧位置、パネル幅、相関図ピン座標などの UI 状態を保存・復元。 |
| `ManuscriptText.cs` | 116 | `ManuscriptText` | 早期单章 TXT 读取与全书 TXT 导出（支持 `=== 卷名 ===` 分卷标题输出）。 | 単章 TXT 読込および巻構成対応の全編 TXT エクスポート。 |
| `TxtBookImporter.cs` | 537 | `TxtEncodingOption`, `TxtImportMode`, `TxtChapterDraft`, `TxtImportPreview`, `TxtBookImporter` | 多编码自动探测、`\0` 清理、二进制拦截与多语言网文章/卷智能切分预览。 | 文字コード自動判定、バイナリ遮断、日中英の章・巻見出し自動分割ロジック。 |
| `TxtImportDialog.cs` | 324 | `TxtImportDialog`, `EncodingChoice`, `ChapterListItem` | TXT 智能导入预览弹窗，支持手动切换编码并选择新建书或追加至当前书。 | TXT インポート確認ダイアログ（文字コード手動切替・新規／追記選択）。 |
| `VolumeOutlineModel.cs` | 216 | `VolumeStats`, `VolumeOutlineModel` | 分卷增删改移、章节归卷/跨卷重排、卷与全书非空白字数统计及节拍卡 CRUD。 | 巻管理、章の巻移動・並び替え、文字数集計、章ビート CRUD の純粋ロジック。 |
| `FindReplaceModel.cs` | 307 | `FindReplaceOptions`, `FindMatch`, `ReplacePreviewItem`, `ReplaceUndoBatch`, `FindReplaceEngine` | 仅限正文章节的查找/替换引擎（500ms 防 ReDoS 正则、零宽跳过、撤销批次）。 | 本文限定の検索・置換エンジン（500ms 正規表現タイムアウト・置換アンドゥ対応）。 |
| `FindReplaceWindow.cs` | 283 | `FindReplaceWindow` | 查找与替换对话框（`Ctrl+F` / `Ctrl+H`），提供全书匹配预览与撤销上次替换。 | 検索・置換ウィンドウ（全章プレビュー・直前置換の取り消し）。 |
| `ChapterSnapshotStore.cs` | 304 | `ChapterSnapshot`, `DiffKind`, `DiffRow`, `DiffSummary`, `ChapterSnapshotStore`, `LineDiffEngine` | 书架外 `Snapshots/` 目录历史快照管理（去重/上限/恢复保护）与 LCS 行级差异引擎。 | 作品 JSON を汚さない外部スナップショット管理と行単位 LCS 差分計算。 |
| `ChapterSnapshotWindow.cs` | 305 | `ChapterSnapshotWindow` | 历史快照列表、左右并排 Diff（支持“仅看差异”）与安全恢复窗口。 | スナップショット履歴閲覧・左右差分比較・復元ウィンドウ。 |
| `WritingStatsModel.cs` | 262 | `DailyWritingRecord`, `WritingStatsData`, `WritingStatsSummary`, `WritingStatsStore`, `FocusTimerMode`, `FocusTimerStatus`, `FocusTimerState` | 独立 `writing-stats.json` 存储、正向码字增量统计、目标进度、连续天数与专注计时器状态机。 | 正方向のみの執筆文字数集計、連続記録、目標管理、ポモドーロ風タイマー状態。 |
| `WritingStatsWindow.cs` | 315 | `WritingStatsWindow` | 码字统计、近 14 天柱状图、每日/全书目标设置与 15/25/45/60 分钟专注计时器窗口。 | 執筆統計グラフ・目標設定・集中タイマーの UI ウィンドウ。 |
| `BuiltInShowcaseBooks.cs` | 1,870 | `ShowcaseEdition`, `BuiltInShowcaseBooks` | 纯逻辑生成中日双语《三国演义》全功能示范书（各 9 章、22 角色、36 关系、7 模板、三级地图）。 | 日中バイリンガル『三国志演義』フル機能サンプル作品をコードで動的生成。 |

#### (C) 知识库、设定集（Codex）与花笺便签 / 知識ベース・設定資料集・花箋メモ

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `KnowledgeBase.cs` | 555 | `KbFieldKind`, `RelationCategory`, `RelationStrength`, `KbRelationMeta`, `KbField`, `KbType`, `KbSource`, `KbValue`, `KbCard`, `KnowledgeBase`, `KbIssue`, `KnowledgeRules` | 结构化知识库核心模型（自定义类型、字段、选项、卡片、关系元数据、原文出处快照与校验规则）。 | カスタム型・項目・カード・出典スナップショット・関係メタデータの基盤モデル。 |
| `KnowledgeBaseWindow.cs` | 2,265 | `KnowledgeBaseWindow` | 通用知识库管理主窗口（卡片列表、详情与跳回原文）。 | 汎用知識ベース管理のメインウィンドウ。 |
| `KnowledgeBaseWindow.Edit.cs` | 422 | `KnowledgeBaseWindow` (partial) | 知识库卡片新建与动态字段表单编辑分部类。 | カード作成・動的項目フォーム編集の分割クラス。 |
| `KnowledgeBaseWindow.Manage.cs` | 790 | `KnowledgeBaseWindow` (partial) | 知识库自定义类型、字段与下拉选项管理分部类。 | カスタム型・項目・選択肢スキーマ管理の分割クラス。 |
| `KnowledgeBaseWindow.Relations.cs` | 1,303 | `KnowledgeBaseWindow` (partial) | 知识库卡片交叉引用与有向关系编辑分部类。 | カード間リンク・有向関係編集の分割クラス。 |
| `NovelTemplates.cs` | 379 | `TemplateFieldSpec`, `TemplateTypeSpec`, `NovelTemplate`, `TemplatePlan`, `NovelTemplates`, `TemplateInstaller` | 四类题材知识库模板定义与无损增量安装器（仅补充缺失类型/字段）。 | 4 ジャンルの設定テンプレート定義と非破壊マージ導入ロジック。 |
| `TemplatePickerDialog.cs` | 192 | `TemplatePickerDialog` | 题材模板选择与安装预览对话框。 | ジャンルテンプレート選択・差分プレビューダイアログ。 |
| `MemoModel.cs` | 293 | `MemoColorStyle`, `MemoColors`, `MemoSource`, `Memo`, `MemoOrigin`, `MemoRow`, `MemoModel` | 花笺灵感便签与设定集条目的数据模型（6 色纸面、置顶、软删除、出处与排序检索）。 | 6 色花箋メモおよび設定資料アイテムのデータモデル・検索・ソート。 |
| `MemoPanel.cs` | 1,000 | `MemoPanel` | 右栏轻量设定集/灵感入口（支持水平拖拽 `GridSplitter`、筛选、快速编辑与置顶）。 | 右パネルの設定・メモ簡易ビュー（分割リサイズ・絞込・編集対応）。 |
| `MemoTileWindow.cs` | 721 | `MemoTheme`, `MemoTileWindow`, `QuickMemoDialog` | 桌面置顶花笺贴片浮窗与 `Ctrl+Shift+M` 随手快记弹窗。 | 最前面表示の付箋ウィンドウおよびクイックメモ入力ダイアログ。 |
| `CodexModel.cs` | 1,056 | `CodexTemplateKind`, `CodexFolder`, `CodexTreeNode`, `CodexDiagramNode`, `CodexDiagramEdge`, `CodexTimelineEvent`, `CodexStructure`, `CodexTemplateCatalog`, `CodexExport` | 设定集多层文件夹树与 7 类原生结构化模板（导图/关系/组织/时间线/属性表/族谱/文字卡）模型与规则。 | 多階層フォルダおよび 7 種の構造化テンプレートのデータモデルと規則。 |
| `CodexTemplateViews.cs` | 1,759 | `CodexTemplatePickerDialog`, `CodexTreeEditor`, `CodexDiagramEditor`, `CodexTimelineEditor`, `CodexStatTableEditor` | 7 类结构化模板的原生 WPF 交互编辑器与模板选择器。 | 7 種テンプレートのネイティブ WPF エディタ群と選択ダイアログ。 |
| `CodexWindow.cs` | 1,700 | `CodexWindow` | 独立可最大化设定集大页面（左侧文件夹树、网格/列表视图、角色同步投影、回收站与复制导出）。 | 最大化可能な設定資料集ウィンドウ（フォルダツリー・カード一覧・ゴミ箱）。 |

#### (D) 角色、关系图与全局时间轴 / キャラクター・相関図・年表

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `CharacterModel.cs` | 815 | `RoleFields`, `CharacterAttribute`, `CharacterRelation`, `RelationAddResult`, `CharacterModel`, `MergeOutcome` | 角色单源模型（与 `KnowledgeBase` 共享存储）、自由扩展属性、有向关系与非破坏性合并逻辑。 | キャラクター情報のシングルソース操作、拡張属性、有向関係マージ処理。 |
| `CharacterPanel.cs` | 1,230 | `CharacterUi`, `CharacterPanel`, `CharacterMappingDialog` | 右栏角色检索/阵营筛选面板与字段映射对话窗。 | 右パネルのキャラ一覧・勢力絞込・マッピング設定 UI。 |
| `CharacterWindow.cs` | 1,627 | `CharacterWindow`, `AttributeDialog`, `RelationEditInput`, `RelationDialog` | 角色详情档案窗、扩展属性编辑、关系编辑及「生成立绘提示词」快捷入口。 | キャラ詳細編集・属性／関係ダイアログ・画像プロンプト連携入口。 |
| `LinkCharacterDialog.cs` | 222 | `LinkCharacterChoice`, `LinkCharacterDialog` | 从正文选中文字一键关联已有角色或新建角色的弹窗（`Ctrl+Alt+C`）。 | 本文選択箇所からキャラを紐付け・新規作成するダイアログ。 |
| `RelationGraph.cs` | 176 | `GraphNode`, `GraphEdge`, `GraphMissingReference`, `RelationGraph` | 从知识库构建只读关系图快照，支持 `CreateCustom` 供时间轴剧情进度投影。 | 相関図の読み取り専用グラフモデル。年表スライダーの動的投影にも対応。 |
| `ForceLayout.cs` | 152 | `ForceLayout` | 纯数值力导向图布局算法（斥力/引力迭代与边界约束）。 | 力学モデルによるノード自動配置アルゴリズム。 |
| `GraphSurface.cs` | 904 | `GraphSurface` | 自定义 WPF 关系图画布（拖动固定节点、有向箭头、线型强度、阵营色、缩放与标签避让裁切）。 | 相関図のカスタム描画キャンバス（ドラッグ・矢印・勢力色・ズーム・クリッピング）。 |
| `GraphPngExporter.cs` | 345 | `GraphPngExporter` | 将当前关系图渲染为带图例的高分辨率 PNG 图片。 | 現在の相関図を高解像度 PNG として出力。 |
| `CharacterGraphWindow.cs` | 1,760 | `CharacterGraphWindow` | 关系图独立窗口：多维筛选、画布内直接编辑关系、固定布局持久化与剧情进度演化滑块回放。 | 相関図ウィンドウ（絞込・直接編集・座標保存・年表進捗スライダー再生）。 |
| `TimelineEvolutionModel.cs` | 429 | `TimelineEvent`, `CharacterStateChange`, `RelationStageChange`, `WorldTimeline`, `MapLocationRef`, `StoryProgressStep`, `EvolvedGraphSnapshot`, `TimelineEvolutionModel` | 全局时间轴事件、角色状态/阵营演化与关系阶段演化纯逻辑引擎（含只读关系图进度投影）。 | 世界観年表イベント・キャラ／関係の時間経過進化エンジン（非破壊投影）。 |
| `TimelineWindow.cs` | 654 | `TimelineWindow` | 全局时间轴与演化双 Tab 管理窗，打通 **时间轴 ↔ 三级地图 ↔ 原文** 三向闭环跳转。 | 年表＆進化管理ウィンドウ（年表・3 階層マップ・本文の 3 方向ジャンプ）。 |

#### (E) 三级像素地图与模板系统 / 3 階層ドット絵マップ

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `MapModel.cs` | 551 | `MapMarkerKind`, `MapMarker`, `SubMapEntry`, `NovelMap`, `MapIcons`, `MapRules` | 三级地图核心结构（标记、子图字典 `SubMaps`、校验规则与与设定集/卡片 ID 绑定）。 | 3 階層マップのデータ構造・ピン定義・整合性チェック規則。 |
| `TerrainModel.cs` | 759 | `TerrainDefinition`, `TerrainLayer`, `TerrainColors`, `TerrainRules`, `TerrainPresets`, `TerrainPacking`, `TerrainLayerJsonConverter`, `MapHistoryEntry`, `TerrainStroke`, `TerrainHistory`, `TerrainPainter` | 地形网格、RLE 紧凑压缩与自定义 JSON 转换器、分层独立撤销栈与笔刷/直线/矩形/填充算法。 | 地形グリッド、RLE 圧縮、カスタム JSON 変換、階層別アンドゥ、描画ツール演算。 |
| `MapAssets.cs` | 268 | `MapAssetKind`, `MapAsset`, `MapAssets` | 地图地点资产分类定义（城镇/港口/宗门/秘境/遗迹等）。 | マップ地点アイコン資産のカテゴリ定義。 |
| `PixelArt.cs` | 72 | `PixelArt` | 将字符像素阵解码为 WPF `WriteableBitmap` / `BitmapSource` 工具。 | ピクセル配列データを WPF 画像ソースへ変換する軽量ユーティリティ。 |
| `TileSet.cs` | 816 | `TileSet`, `TileArt` | 原创 16×16 像素地形瓦片、道路/水岸 Auto-Tile 与地点图标点阵资产。 | オリジナル 16×16 ドット絵タイル、Auto-Tile、地点アイコン定義。 |
| `MapSurface.cs` | 2,049 | `TerrainTool`, `MapRightClickAction`, `MapSurface` | 高性能像素地图画布：`32×32` 分块缓存与视口裁剪、光标中心缩放、平移、悬停预览与右键菜单。 | 32×32 チャンクキャッシュ描画・ズーム・パン・ホバープレビュー対応キャンバス。 |
| `MapPngExporter.cs` | 112 | `MapPngExporter` | 将当前层级像素地图及标记导出为高清 PNG。 | 現在のマップ階層を高解像度 PNG として書き出し。 |
| `MapTemplateModel.cs` | 687 | `MapTemplate`, `MapTemplateRules`, `BuiltInMapTemplates` | 可分享 `.novelsoul-map.json` 模板模型、内置模板与导入安全校验（自动剥离原书关联 ID）。 | 共有用マップテンプレート構造・内蔵テンプレート・安全検証ロジック。 |
| `MapTemplateStore.cs` | 173 | `MapTemplateStore` | 本地地图模板目录存取与导入导出。 | ローカルマップテンプレートの保存・読込・エクスポート。 |
| `MapTemplateDialog.cs` | 729 | `SaveMapTemplateDialog`, `MapTemplateDialog`, `MapSizeDialog`, `SubMapCreateSpec`, `CreateSubMapDialog` | 保存/套用地图模板、调整画布尺寸与创建下钻子地图弹窗群。 | テンプレート保存・適用・サイズ変更・子マップ作成ダイアログ群。 |
| `MapEditorWindow.cs` | 2,223 | `MapEditorWindow` | 独立三级地图制作器：顶部面包屑、分层撤销、下钻/返回、标记关联设定集与 AI 地图规划入口。 | 3 階層マップエディタ（パンくずリスト・ドリルダウン・設定リンク・AI 連携）。 |

#### (F) 多 AI 提供方、基础设施与 Skill 注册表 / AI 基盤・マルチプロバイダ・スキル

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `SecretProtector.cs` | 172 | `SecretProtector` | 调用 Win32 `crypt32.dll` DPAPI 本机加解密 API Key，并提供环境变量回退。 | Win32 DPAPI による API キー暗号化・復号と環境変数参照。 |
| `AiSettings.cs` | 680 | `AiProviderKind`, `AiHardwareTier`, `AiHostScope`, `AiTierPreset`, `AiHardwareReport`, `AiProfile`, `AiSettings`, `AiSettingsRules`, `AiHardwareDetector`, `AiSettingsStore` | 多提供方配置（v2 兼容 v1 迁移）、`nvidia-smi` 硬件三档检测与隐私确认状态持久化。 | マルチプロバイダ設定（v1→v2 自動移行）、GPU 検出による 3 段階プリセット。 |
| `OllamaClient.cs` | 701 | `AiErrorKind`, `AiChatMessage`, `AiChatRequest`, `AiProbeResult`, `AiChatResult`, `AiStructuredValidationResult`, `AiStructuredRetryResult`, `AiEmbedRequest`, `AiEmbedResult`, `OllamaClient` | 统一 AI 调用门面：Ollama NDJSON 流式、嵌入、路由至各适配器、`GenerateStructuredWithRetryAsync` 校验回喂重试与取消。 | 統一 AI クライアント。ストリーミング、構造化検証リトライ、キャンセル、Mock 注入に対応。 |
| `AiProviders.cs` | 1,173 | `AiCliProbeResult`, `AiCliInvocation`, `AiCliRunResult`, `IAiCliRunner`, `DefaultAiCliRunner`, `AiOpenAiAdapter`, `AiGeminiAdapter`, `AiCliAdapter` | OpenAI/DeepSeek SSE 与 `json_schema` 降级、Gemini 请求头鉴权、Codex/Gemini CLI 只读沙箱子进程与进程树终止。 | OpenAI 互換 / DeepSeek / Gemini API / Codex・Gemini CLI アダプタ実装。 |
| `AiSkillRegistry.cs` | 346 | `AiSkillIds`, `AiSkillDefinition`, `AiSkillRegistry` | 零依赖 `SKILL.md` 混合加载器（C# 默认兜底 + 本地文件可选覆写，代码锁死安全边界与温度钳位）。 | 6 種の `SKILL.md` を安全に読み込むハイブリッドレジストリ（既定値フォールバック付き）。 |
| `AiContextBuilder.cs` | 281 | `AiContextOptions`, `AiContextBuilder` | 严格按单书隔离构建上下文，支持章节梗概、关键词/别名触发置顶与硬件档位字符预算截断。 | 単一作品限定で文字数予算・キーワード優先・章梗概を考慮したコンテキスト生成。 |
| `AiPanel.cs` | 948 | `AiPanel` | 右栏 AI 创作面板：按书隔离会话、顶部预设热切换、上下文勾选、4 大讨论预设、归档至设定集与技能入口。 | 右パネル AI 画面（プロバイダ切替・作品別会話・相談プリセット・設定保存）。 |
| `AiSettingsDialog.cs` | 892 | `AiSettingsDialog` | 多预设 AI 管理弹窗（新增 6 类提供方、硬件检测、连接/CLI 探测、隐私确认与密钥掩码输入）。 | 6 種プロバイダの追加・接続テスト・ハードウェア検出・プライバシー確認設定 UI。 |

#### (G) 六大 AI 创作技能与训练数据导出 / AI 創作スキル・学習データ出力

| 文件 / ファイル | 行数 | 主要类型 / 主な型 | 中文作用 | 日本語での役割 |
|---|---:|---|---|---|
| `AiLoreExtractor.cs` | 1,796 | `AiSuggestionKind`, `AiSuggestionStatus`, `AiDiscussionPreset`, `AiLoreSuggestion`, `AiChapterExtractionResult`, `AiBatchProgress`, `AiApplyUndoRecord`, `AiBookLoreSession`, `AiLoreEntityResolver`, `AiLoreSessionStore`, `AiBatchExtractionJob`, `AiLoreExtractor`, `AiLoreApplier` | 章节资料结构化提取（兼容 `<think>` 剥离/畸形 JSON 容错/长章分片/批量任务）、非破坏性合并与多步撤销。 | 章からのキャラ・関係・設定の自動抽出、バッチ処理、非破壊マージ・多段階アンドゥ。 |
| `AiReviewWindow.cs` | 1,074 | `AiReviewWindow`, `AiSuggestionEditDialog`, `FolderChoice`, `AiArchiveDialog` | AI 提取建议审阅箱（逐条/编辑后/批量采纳、回滚、跳回原文）与对话归档弹窗。 | AI 抽出提案のレビューボックス（採用・編集・無視・ロールバック）とフォルダ保存窓。 |
| `AiImagePromptGenerator.cs` | 856 | `AiImageSubjectKind`, `AiArtStylePreset`, `AiCompositionPreset`, `AiImagePromptInput`, `AiImagePromptData`, `AiImagePromptResult`, `AiImagePromptGenerator` | 从角色/地图地点/设定卡/正文片段生成中英文正反向生图提示词与角色一致性锚点（6 画风 × 6 画幅）。 | キャラ・場所・本文から日英／中英の画像生成プロンプトと一貫性アンカーを作成。 |
| `AiImagePromptWindow.cs` | 560 | `AiImagePromptWindow` | 生图提示词工作窗：对象选择、画风/比例预设、一键复制与原子存入「视觉与改编」文件夹。 | 画像プロンプト生成・コピー・設定資料集保存ウィンドウ。 |
| `AiComicScriptGenerator.cs` | 835 | `AiComicSourceMode`, `AiComicCodexSaveFormat`, `AiComicShot`, `AiComicCharacterAnchor`, `AiComicScript`, `AiComicScriptResult`, `AiComicScriptGenerator` | 将章节或选段拆解为 9 字段漫剧分镜（长文自动分段续号 + 角色外貌锚点），支持 TXT / RFC-4180 CSV 导出。 | 章・選択範囲を 9 項目の漫画・動画コンテに自動分解。TXT/CSV 出力に対応。 |
| `AiComicScriptWindow.cs` | 990 | `AiComicScriptWindow` | 漫剧分镜工作台：卡片/表格双视图编辑、单镜转生图提示词与以 `StatTable`/文字卡存入设定集。 | コンテ台本エディタ（カード／表切替・1 カット画像プロンプト化・保存）。 |
| `AiMapPlanner.cs` | 782 | `AiMapStyle`, `AiMapApplyMode`, `AiMapPlan`, `AiMapPlanRequest`, `AiMapPlanResult`, `AiMapPlanner`, `ProceduralMapGenerator` | AI 空间规划 JSON 解析与程序化多八度噪声地形生成器（港口/陆地吸附与同书 `MemoId` 自动关联）。 | AI 空間計画とプロシージャル地形生成（シード再抽選・設定カード自動リンク）。 |
| `AiMapPlanWindow.cs` | 403 | `AiMapPlanWindow` | AI 地图规划预览、Seed 重随与作为当前图/子图应用弹窗。 | AI マップ生成プレビュー・シード変更・適用ウィンドウ。 |
| `BookRagIndex.cs` | 618 | `RagSourceKind`, `RagRetrievalMode`, `RagChunk`, `RagHit`, `RagSearchResult`, `RagCitationVerification`, `AiAskBookResult`, `BookRagChunker`, `BookRagTokenizer`, `BookRagRetriever`, `AiAskBookService` | 单书 RAG 切片与索引：中文 Bigram BM25 + 可选 Ollama 向量 RRF 融合、按书缓存与 `[1]..[K]` 引用核验。 | 単一作品 RAG 検索（Bigram BM25＋Embedding RRF 統合）と引用検証サービス。 |
| `AiAskBookWindow.cs` | 398 | `AiAskBookWindow` | 本地「问书（RAG）」问答窗：流式回答、检索模式徽章与点击证据卡跳回原文/角色/设定集/地图。 | Ask-Book 質疑応答ウィンドウ（出典カードクリックで本文等へジャンプ）。 |
| `AiConsistencyChecker.cs` | 476 | `ConsistencyCategory`, `ConsistencySeverity`, `ConsistencyIssueStatus`, `AiConsistencyIssue`, `AiConsistencyProgress`, `AiConsistencyCheckResult`, `AiConsistencyChecker` | 设定一致性排查引擎：按章/范围/全书分片对照时序事实基线（`BuildFactBaseline`）定位矛盾。 | 時系列ベースラインに基づく章・全編の設定矛盾チェックエンジン。 |
| `AiConsistencyWindow.cs` | 514 | `ConsistencyScopeMode`, `AiConsistencyWindow` | 设定一致性检查窗口：严重度/类别筛选、暂停/取消、精准跳回原文偏移、导出 TXT 与存设定集。 | 矛盾検査ウィンドウ（重要度絞込・一時停止・本文オフセットジャンプ）。 |
| `AiDatasetExporter.cs` | 667 | `AiDatasetFormat`, `AiDatasetCategory`, `AiDatasetExportOptions`, `AiDatasetSample`, `AiDatasetBuildResult`, `AiModelfileOptions`, `AiModelfileResult`, `AiDatasetExporter` | 对齐 LLaMA-Factory / Unsloth 导出 ShareGPT / Alpaca JSONL 与 Ollama `Modelfile` 模板（只读不改原书）。 | 単一作品データを ShareGPT / Alpaca JSONL および `Modelfile` 形式で出力。 |
| `AiDatasetExportWindow.cs` | 390 | `AiDatasetExportWindow` | 训练数据导出预览与自定义模型 4 步离线微调指引窗口。 | 学習データ出力設定・プレビュー・微調整ガイドウィンドウ。 |

#### (H) 多语言国际化（i18n） / 多言語リソース（全 17 ファイル）

| 文件 / ファイル | 行数 | 中文作用 | 日本語での役割 |
|---|---:|---|---|
| `Localization.cs` | 135 | 语言枚举（`zh-CN` / `ja-JP` / `en-US`）、实时切换事件、偏好存取与查找回退引擎。 | 言語切替エンジン、イベント通知、設定永続化。 |
| `Strings.cs` | 52 | 词条静态类入口与通用基础词条。 | 翻訳辞書エントリポイントおよび共通基本文字列。 |
| `Strings.Writer.cs` | 317 | 写作主窗、书架、章节与导出导入词条。 | メイン執筆画面・本棚・インポート関連文字列。 |
| `Strings.Knowledge.cs` | 503 | 知识库类型、字段、卡片与模板词条。 | 知識ベース・型・項目・テンプレート文字列。 |
| `Strings.Map.cs` | 529 | 像素地图编辑器、地形、工具与子地图词条。 | マップエディタ・地形・ツール・子マップ文字列。 |
| `Strings.Relations.cs` | 65 | 人物关系分类与强度词条。 | 人物関係のカテゴリ・強度文字列。 |
| `Strings.Day16.cs` | 260 | 角色档案与关系图打磨词条。 | キャラ詳細・相関図強化関連文字列。 |
| `Strings.Codex.cs` | 123 | 设定集文件夹与 7 类结构模板词条。 | 設定資料集・7 種構造化テンプレート文字列。 |
| `Strings.Task19.cs` | 94 | TXT 智能导入与本地 Ollama 基础设施词条。 | TXT インポート・Ollama 基盤文字列。 |
| `Strings.Task20.cs` | 118 | AI 资料提取审阅箱与讨论预设词条。 | AI 抽出レビューボックス・相談プリセット文字列。 |
| `Strings.Task20_5.cs` | 48 | 内置双语《三国演义》示范书导入词条。 | 『三国志演義』サンプル作品インポート文字列。 |
| `Strings.Task21.cs` | 447 | 生图提示词与 AI 漫剧分镜工作台词条。 | 画像プロンプト・コンテ台本関連文字列。 |
| `Strings.Task22.cs` | 102 | AI 地图规划、问书 RAG 与一致性检查词条。 | AI マップ・Ask-Book・整合性検査文字列。 |
| `Strings.Task23.cs` | 135 | 单书训练数据导出与 Modelfile 词条。 | 学習データ出力・Modelfile 関連文字列。 |
| `Strings.Task24.cs` | 53 | 多 AI 提供方与 CLI 预设管理词条。 | マルチ AI プロバイダ・CLI 設定文字列。 |
| `Strings.Task25.cs` | 37 | 分卷目录与章纲节拍板词条。 | 巻構成・章アウトライン関連文字列。 |
| `Strings.Task26.cs` | 92 | 查找替换、历史快照 Diff 与码字统计词条。 | 検索置換・スナップショット・執筆統計文字列。 |
| `Strings.Task27.cs` | 73 | 全局时间轴、演化编辑与进度回放词条。 | 年表・キャラ進化・進捗再生文字列。 |

---

### 4.2 自动化测试工程 / 自動テストプロジェクト

- **`src/NovelsoulChecks/`（19 `.cs`，5,755 行，567 PASS / 0 FAIL）**：纯 .NET 10 控制台工程（直接 `<Compile Include>` 引用主程序纯逻辑文件，脱离 WPF 运行，兼带 `--seed-shelf` 预置双语示范书功能）。包含 `Program.cs`、`Day16CoreChecks.cs` 以及 `Task13CoreChecks.cs` ~ `Task27CoreChecks.cs`（含 `Task20_5CoreChecks.cs`、`Task22_5CoreChecks.cs`）。
- **`src/NovelsoulWindowChecks/`（23 `.cs`，10,364 行，471 PASS / 0 FAIL）**：WPF STA 线程自动化测试工程，直接启动真实窗口、验证绑定/布局/三语切替与可注入 Mock HTTP/CLI 响应。包含 `Program.cs`、`GraphChecks.cs`、`LocalizationChecks.cs`、`Day16WindowChecks.cs`、`Day16FixChecks.cs`、`Day16Fixed2Checks.cs`、`UserDeleteAndExitChecks.cs` 以及 `Task13WindowChecks.cs` ~ `Task27WindowChecks.cs`（含 `Task20_5WindowChecks.cs`）。

### 4.3 技能、文档与发布脚本 / スキル・ドキュメント・配布スクリプト

| 路径 / パス | 中文作用 | 日本語での役割 |
|---|---|---|
| `Skills/<id>/SKILL.md` (6 份) | 标准化 AI Skill 规范（`ask-book-rag`, `comic-storyboard`, `consistency-check`, `image-prompt`, `lore-extract`, `map-planner`），发布时自动同步到 `App/Skills/`。 | 6 種の標準化 AI スキル定義。ビルド時に `App/Skills/` へ自動同期。 |
| `docs/DSH-Task-13..27*.md` | 17 份分阶段开发任务单与验收记录。 | 各フェーズの開発タスク定義書と検収記録。 |
| `docs/ROADMAP-v2.md`, `ROADMAP-v3.md` | v2.0 与 v3.0 产品技术演进路线图。 | v2.0 / v3.0 開発ロードマップ。 |
| `build-and-publish.cmd` | 一键构建、运行核心测试、发布至 `App/Novelsoul.exe` 并同步 `Skills/`。 | ビルド・コアテスト・ローカル発行の一括スクリプト。 |
| `pack-portable.cmd` | 本地打包自包含绿色便携版 `dist/Novelsoul-win-x64-portable.zip`。 | .NET 同梱ポータブル ZIP 作成スクリプト。 |
| `.github/workflows/release.yml` | 推送 `v*` 标签自动运行核心测试并发布便携版/轻量版 ZIP 与 `SHA256SUMS.txt` 至 GitHub Releases。 | `v*` タグで自動テスト＆ GitHub Releases 公開を行う CI/CD。 |
| `NovelsoulSamples/` | 原创虚构示例备份包（《灰潮纪行》《雨夜档案室》）。 | オリジナル検証用サンプルバックアップ。 |
