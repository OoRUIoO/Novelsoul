<div align="center">

# Novelsoul (书魂)

[简体中文](README.md) | [日本語](README.ja.md) | **English**

[![Latest Release](https://img.shields.io/github/v/release/OoRUIoO/Novelsoul?label=Download&color=2ea043)](https://github.com/OoRUIoO/Novelsoul/releases/latest)
[![Release Build](https://img.shields.io/github/actions/workflow/status/OoRUIoO/Novelsoul/release.yml?label=Release%20CI)](https://github.com/OoRUIoO/Novelsoul/actions/workflows/release.yml)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6)]()
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**A Local-First Long-Form Novel Writing & Worldbuilding Studio for Windows**  
Built natively with `.NET 10` + `WPF` · **Zero Third-Party NuGet Dependencies** · 100% Offline-Capable with Optional Local Ollama AI · Built-in Chinese / Japanese / English UI

</div>

---

## 📥 Download & Run (Zero-Install Portable Edition)

> **No `.NET` SDK or programming tools required!** Do not click the green `Code` button at the top — just click the portable download link below:

### 👉 [**1-Click Direct Download: `Novelsoul-win-x64-portable.zip` (Windows 10/11 64-bit)**](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-portable.zip)

1. **Download**: Click the link above to download `Novelsoul-win-x64-portable.zip` directly (or browse all versions & SHA256 checksums on [GitHub Releases](https://github.com/OoRUIoO/Novelsoul/releases/latest)).
2. **Unzip**: Extract the ZIP to your Desktop or any normal writable folder (avoid protected folders like `C:\Program Files`).
3. **Run**: Double-click **`Novelsoul.exe`** to start writing immediately!
   - Because `portable.mode` is included, all your manuscripts and worldbuilding data are saved inside the sibling `Books` folder (pre-loaded with bilingual Chinese & Japanese *Romance of the Three Kingdoms* showcase books), making the entire folder USB-portable.
   - **First-Run SmartScreen Tip**: Because this free open-source binary is unsigned, Windows SmartScreen may show a blue warning dialog on first launch. Click **"More info" → "Run anyway"**.
   - **Lightweight Edition (Optional)**: If you already have the `.NET 10 Desktop Runtime` installed, you can download the smaller [`Novelsoul-win-x64-light.zip`](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-light.zip).

---

## Core Design Principles

1. **Local-First Privacy & Manuscript Safety**: Every chapter, character sheet, codex entry, pixel map, and AI chat session is stored locally as human-readable JSON with atomic writes and automatic `.bak` backups. No accounts, no cloud lock-in, no telemetry.
2. **Strict AI Safety Boundary**: Local AI assists with lore extraction, plot brainstorming, image prompts, and comic storyboards — **it never modifies your chapter prose directly**. All extracted suggestions flow into a review inbox with per-item "Accept / Edit & Accept / Ignore" and multi-step Undo.
3. **Zero External Dependencies**: Pure native `.NET 10` + `WPF` with zero third-party NuGet packages and instant live switching across `en-US`, `zh-CN`, and `ja-JP`.

---

## Key Features

### ✍️ 1. Long-Form Manuscript Workbench & Smart TXT Importer
- **Focused Drafting**: Chapter organization, distraction-free themes, automatic per-book window/scroll state memory, and bidirectional provenance jumps between manuscript excerpts and Codex / Character entries (`Ctrl+Alt+M` / `Ctrl+Alt+C`).
- **Smart Whole-Book TXT Importer**: Auto-detects `UTF-8 (BOM)`, `UTF-16 LE/BE`, `UTF-8`, `GB18030 (GBK)`, and `Shift-JIS` (with live encoding override), strips stray `\0` null bytes, blocks binary files, and accurately splits multi-language chapter headings (Chinese, Japanese, English, volume-prefixed chapters, prologues/epilogues) into either a new book or appended chapters.

### 🗂️ 2. Codex (Worldbuilding Encyclopedia) & Floral Inspiration Memos
- **Nested Folders & Cards**: Dedicated `CodexWindow` with multi-level folders, grid/list views, soft-delete recycle bin, and strict per-book isolation.
- **Distraction-Free Floral Memos**: 6 soft stationery paper themes, zero Markdown clutter, `Ctrl+Shift+M` instant capture dialog, and always-on-top desktop sticky tiles (`MemoTileWindow`).
- **7 Native Structured Templates**: Copy on demand into any folder — Text Card, Mind Map, Relationship Diagram, Org Chart, Timeline, Stat/Gear Table, and Family Tree (with card cross-linking).

### 🕸️ 3. Character Profiles & Faction Relationship Graph
- **Single Source of Truth**: Characters sync seamlessly with the Codex `Characters` folder, supporting faction colors, tags, aliases, and custom appearance/attire/weapon attributes.
- **Interactive Relationship Canvas**: Directed edges with 4 relationship categories, 3 strength levels, and notes; direct in-canvas editing, persistent pinned layouts, and high-DPI PNG export.

### 🗺️ 4. Three-Level Intuitive Pixel Map Maker
- **3-Level Map Drill-Down**: Navigate **World → Region → City / Sect / Secret Realm / Ruins** with top breadcrumbs and per-level Undo stacks.
- **Large-Map Performance**: Up to `512×512` (262,144 tiles) with backward-compatible RLE compression, `32×32` chunk-cached viewport rendering, Auto-Tile roads/shores, and original 16×16 pixel landmarks.
- **Shareable Templates & Codex Links**: Import/export `.novelsoul-map.json` templates, export crisp PNGs, and jump bidirectionally between map markers and Codex cards.

### 🏮 5. Built-in Bilingual *Romance of the Three Kingdoms* Showcase Books
Includes two zero-copyright-risk flagship showcase books (re-importable anytime via **More → Import Built-in Showcase Books**):
- **《三国演义 · 群雄逐鹿》** (public-domain classical Chinese chapters)
- **『三国志演義 · 群雄割拠』** (fresh modern Japanese edition adapted from the public-domain text)

Each book features 9 chapters, 22 characters across 4 factions, 36 directed provenance-linked relationships, 3-level Codex folders covering all 7 structured templates, and a complete 3-level pixel map (*Thirteen Provinces → Jingzhou → Red Cliffs Camp*).

### 🤖 6. Local Ollama AI Creative Assistant (Optional, 100% Offline)
Runs entirely on your machine via [Ollama](https://ollama.com/) with strict per-book context isolation (all writing, codex, graph, and map tools work 100% without Ollama):
- **3-Tier Hardware Presets**:
  | Tier | Target Hardware | Recommended Model | Fallback Model | Context Budget |
  |---|---|---|---|---|
  | `Light` | iGPU / 4GB VRAM / CPU | `qwen3:4b` | `qwen3:1.7b` | 4,096 chars |
  | `Standard` | 8GB VRAM GPU (Recommended) | `qwen3:8b` | `qwen3:4b` | 8,192 chars |
  | `Enhanced` | 16GB+ VRAM GPU | `qwen3:14b` | `qwen3:8b` | 16,384 chars |
- **Structured Lore Extraction & Review Inbox**: Extract new characters, incremental trait updates, relationships, and worldbuilding entries from single chapters or chapter ranges (with progress bar, pause/resume, cancel, jump-to-source, non-destructive merge, and multi-step Undo).
- **Plot Discussion Presets**: Built-in presets for Plot Brainstorming, Character Consistency, Foreshadowing, and Naming — archive any reply into any Codex folder in one click.
- **Character & Scene Image Prompt Generator**: Generate bilingual prompts (SD / ComfyUI / Midjourney `--ar`), negative prompts, and character consistency anchors from character profiles, 3-level map markers, codex cards, or selected prose (6 art styles × 6 aspect ratios).
- **AI Comic Storyboard Workbench**: Break chapters or excerpts into 9-column professional storyboards (shot #, scale, camera/transition, visual description, character action/expression, dialogue, narration, SFX/BGM, duration) with card/table views, per-shot image prompt generation, Codex saving, and `.txt` / `.csv` export.
- **AI Map Planner, Ask-Book (RAG) & Consistency Checker**: Procedural terrain generator paired with spatial planning JSON; local Ask-Book RAG combining Bigram BM25 with optional embeddings and clickable source citations; chapter/full-book consistency contradiction checks with exact offset jumps.
- **Standardized AI Skills & Single-Book Dataset Export**: 6 standardized `Skills/<id>/SKILL.md` definitions loaded via zero-dependency `AiSkillRegistry`, plus single-book ShareGPT / Alpaca JSONL export and Ollama `Modelfile` generation for external Unsloth / LLaMA-Factory fine-tuning.

### 🚀 7. v3.0 Highlights (Phases 12–15)
- **Unified Multi-AI Providers**: Supports local Ollama alongside `OpenAI Compatible`, `DeepSeek`, `Gemini API`, `Codex CLI`, and `Gemini CLI` with Win32 DPAPI encrypted keys and live profile switching from the right panel.
- **Volume → Chapter Hierarchy & Outline Board**: Full volume CRUD, cross-volume chapter reordering, word counts, split synopsis/beat outline board (never alters prose), and volume-aware TXT import/export.
- **Find/Replace, Snapshots & Writing Stats**: Prose-only regex find/replace with 500ms ReDoS guard and Undo; external `Snapshots/` history with LCS side-by-side diff; positive-delta word count stats, streaks, and focus timer.
- **Global Timeline & Character Evolution**: Track events, faction/state shifts, and relationship stages with 3-way jumps (**Timeline ↔ 3-Level Map ↔ Manuscript**) and read-only progress slider replay in the relationship graph.
- **Bilingual Technical Archive (ZH/JA)**: Full stack breakdown and per-file source catalog in [docs/TECHNICAL_ARCHIVE_ZH_JA.md](docs/TECHNICAL_ARCHIVE_ZH_JA.md).

---

## ⚙️ Optional Local AI Setup (Ollama)

1. Install [Ollama](https://ollama.com/).
2. Pull a model matching your GPU VRAM (e.g., for an 8GB VRAM GPU):
   ```powershell
   ollama pull qwen3:8b
   ```
3. Open Novelsoul → right-side **AI Panel → AI Settings** → click **Detect Hardware & Apply Preset** and **Test Connection**.

---

## 🛠️ For Developers: Building from Source & Automated Tests

### Requirements
- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/) (with Windows Desktop Workload)

### Build & Package

```cmd
# Build, run core checks, and publish to App\Novelsoul.exe
build-and-publish.cmd

# Build self-contained single-file portable ZIP to dist\Novelsoul-win-x64-portable.zip
pack-portable.cmd

# Run directly from source
dotnet run --project src/Novelsoul/Novelsoul.csproj -c Release
```

### Run Automated Test Suites

```powershell
dotnet build src/NovelsoulChecks/NovelsoulChecks.csproj -c Release
src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe

dotnet build src/NovelsoulWindowChecks/NovelsoulWindowChecks.csproj -c Release
src\NovelsoulWindowChecks\bin\Release\net10.0-windows\NovelsoulWindowChecks.exe
```

Current verified baseline: `NovelsoulChecks` **567 PASS / 0 FAIL**, `NovelsoulWindowChecks` **471 PASS / 0 FAIL**.

---

## Acknowledgments

Novelsoul draws workflow and UX inspiration from these open-source projects (design/workflow inspiration only — zero copied source code and zero runtime dependencies):

- [novelWriter](https://github.com/saga-soft/novelWriter) — Chapter organization and cross-reference workflow inspiration
- [Tiled](https://github.com/mapeditor/tiled) — Terrain layers, object layers, and custom properties design inspiration
- [Nodify](https://github.com/miroiu/nodify) — Node graph interaction inspiration
- [Achilng/floral-notepaper](https://github.com/Achilng/floral-notepaper) — Always-on-top sticky tile and quick-capture note UX inspiration
- [Ollama](https://github.com/ollama/ollama) — Local LLM streaming and structured-output API protocol
- [instructor](https://github.com/567-labs/instructor) / [SillyTavern](https://github.com/SillyTavern/SillyTavern) / [graphiti](https://github.com/getzep/graphiti) — Validation-retry loop, keyword context budget, and temporal fact baseline design inspiration
- [LLaMA-Factory](https://github.com/hiyouga/LLaMA-Factory) / [Unsloth](https://github.com/unslothai/unsloth) — ShareGPT / Alpaca JSONL dataset format alignment

---

## License

Released under the [MIT License](LICENSE).
