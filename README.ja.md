<div align="center">

# 书魂 · Novelsoul

[简体中文](README.md) | **日本語** | [English](README.en.md)

[![Latest Release](https://img.shields.io/github/v/release/OoRUIoO/Novelsoul?label=Download&color=2ea043)](https://github.com/OoRUIoO/Novelsoul/releases/latest)
[![Release Build](https://img.shields.io/github/actions/workflow/status/OoRUIoO/Novelsoul/release.yml?label=Release%20CI)](https://github.com/OoRUIoO/Novelsoul/actions/workflows/release.yml)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6)]()
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**ローカルファースト（Local-First）の Windows 長編小説執筆＆世界観構築スタジオ**  
`.NET 10` + `WPF` ネイティブ構築 · **外部 NuGet 依存ゼロ** · オフライン執筆＆ローカル Ollama AI 支援 · 日本語 / 簡体字中国語 / 英語の 3 言語 UI 切替対応

</div>

---

## 📥 かんたんダウンロード（インストール不要・ポータブル版）

> **`.NET` や開発ツールのインストールは不要です！** ページ右上の緑色 `Code` ボタンではなく、下のポータブル版リンクから直接ダウンロードしてください：

### 👉 [**ワンクリック直接ダウンロード：`Novelsoul-win-x64-portable.zip`（Windows 10/11 64-bit）**](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-portable.zip)

1. **ダウンロード**：上のリンクから `Novelsoul-win-x64-portable.zip` をダウンロードします（過去バージョンや SHA256 は [GitHub Releases](https://github.com/OoRUIoO/Novelsoul/releases/latest) で確認できます）。
2. **解凍**：デスクトップや任意のフォルダに ZIP を解凍します（管理者権限が必要な `C:\Program Files` 以外を推奨）。
3. **起動**：フォルダ内の **`Novelsoul.exe`** をダブルクリックするだけですぐに執筆を始められます！
   - 同梱の `portable.mode` により、作品・設定データすべてが同じフォルダ内の `Books` に自動保存され、USB メモリでそのまま持ち運べます（日本語＆中国語の『三国志演義』フル機能サンプル収録済み）。
   - **初回起動時の注意**：オープンソースの未署名実行ファイルのため、初回のみ Windows SmartScreen の青い画面が表示される場合があります。**「詳細情報」→「実行」** をクリックして起動してください。
   - **軽量版（任意）**：すでに `.NET 10 Desktop Runtime` が入っている場合は、容量の小さい [`Novelsoul-win-x64-light.zip`](https://github.com/OoRUIoO/Novelsoul/releases/latest/download/Novelsoul-win-x64-light.zip) も利用できます。

---

## コア設計思想

1. **完全ローカル・プライバシー重視＆原稿保護**：章本文・設定資料・相関図・マップ・AI 会話履歴はすべてローカルに読みやすい JSON で保存され、アトミック書き込みと `.bak` 自動バックアップで原稿消失を防ぎます。アカウント登録やクラウド送信は一切不要です。
2. **厳格な AI 補助境界**：ローカル AI は設定抽出・プロット相談・画像生成プロンプト・漫画／動画コンテ作成のみを担当し、**作者の章本文を直接書き換えることは絶対にありません**。抽出された提案はレビューボックスに入り、「採用 / 編集して採用 / 無視」および複数段階の取り消し（Undo）に対応します。
3. **外部依存ゼロの軽量ネイティブ設計**：サードパーティ NuGet パッケージや重い WebView を使わず、ネイティブ WPF で軽快に動作。アプリ内から `ja-JP` / `zh-CN` / `en-US` をリアルタイムに切り替えられます。

---

## 主な機能

### ✍️ 1. 長編執筆ワークベンチ＆スマート TXT インポート
- **長編に集中できる環境**：章の並び替え・検索・目に優しいテーマ・作品ごとのウィンドウ状態と閲覧位置の自動記憶。本文と設定カード・キャラクター辞典の双方向出典ジャンプ（`Ctrl+Alt+M` / `Ctrl+Alt+C`）に対応。
- **一括 TXT スマート章分割インポート**：`UTF-8 (BOM)`、`UTF-16 LE/BE`、`UTF-8`、`GB18030 (GBK)`、`Shift-JIS` を自動判別（手動切替・リアルタイムプレビュー対応）。壊れた `\0` ヌル文字の自動除去やバイナリファイルのブロック、日本語・中国語・英語の章見出し（`第○話` / `第○章` / `プロローグ` / `Chapter` 等）を認識し、「新規作品として作成」または「現在の作品末尾に追加」できます。

### 🗂️ 2. 設定資料集（Codex）＆花箋メモ
- **多階層フォルダ管理**：独立ウィンドウ（`CodexWindow`）で多階層フォルダツリー、カードグリッド／リスト表示、ゴミ箱からの復元、作品ごとの完全分離をサポート。
- **純粋な発想向け花箋メモ**：Markdown 記号に邪魔されない 6 色の和紙風カラーカード、`Ctrl+Shift+M` での瞬間メモ入力、重要なメモをデスクトップ最前面に貼れる付箋ウィンドウ（`MemoTileWindow`）。
- **7 種のネイティブ構造化テンプレート**：テキストカード、マインドマップ、関係図、組織図、タイムライン（年表）、ステータス／装備表、家系図（カード間リンク対応）を必要に応じて複製して利用可能。

### 🕸️ 3. キャラクター辞典＆勢力相関図
- **シングルソース同期**：キャラクター情報は設定資料集の「📁 人物」フォルダと同一データを共有。勢力カラー、タグ絞り込み、別名、外見・服装・武器などの拡張項目を管理。
- **インタラクティブ相関図**：4 種の関係カテゴリ・3 段階の強度・注釈付きの有向エッジ編集、キャンバス上での直接操作、配置座標の永続化、高解像度 PNG 出力に対応。

### 🗺️ 4. 3 階層ドット絵マップメーカー
- **3 階層ドリルダウン**：「**世界 → 地域 → 都市 / 宗門 / 秘境 / 遺跡**」の最大 3 階層マップに対応し、上部パンくずリストと階層別 Undo スタックを搭載。
- **大規模マップ高速描画**：最大 `512×512`（262,144 マス）まで対応し、RLE 圧縮保存と `32×32` チャンクキャッシュ／ビューポートカリングで軽快に描画。道・水辺の Auto-Tile 自動接続とオリジナル 16×16 地点アイコンを内蔵。
- **テンプレート共有＆双方向リンク**：`.novelsoul-map.json` 形式でのマップテンプレート共有、PNG 出力、マップ上のピンと設定資料集カードの双方向ジャンプが可能。

### 🏮 5. 内蔵・中日バイリンガル『三国志演義』フル機能サンプル
著作権の心配がないパブリックドメイン原典ベース＆新規現代日本語訳のフル機能サンプル 2 作品を同梱（メニュー「その他 → 内蔵サンプルをインポート」からいつでも再導入可能）：
- **『三国志演義 · 群雄割拠』**（パブリックドメイン原典より新規作成した現代日本語版）
- **《三国演义 · 群雄逐鹿》**（明清パブリックドメイン原著章回版）

各作品に 9 章の名場面、4 大勢力 22 名のキャラクターと出典付き相関 36 本、3 階層設定フォルダと全 7 種テンプレート、「漢末十三州 → 荊襄九郡 → 赤壁水陸連環大営」の 3 階層ドット絵マップを完全収録しています。

### 🤖 6. ローカル Ollama AI 創作アシスタント（任意・完全オフライン動作）
すべての AI 機能はローカルの [Ollama](https://ollama.com/) 経由で動作し、作品ごとにコンテキストを厳密に分離します（Ollama 未導入でも執筆・設定・相関図・マップは 100% 利用可能）：
- **ハードウェア 3 段階プリセット**：
  | プリセット | 想定環境 | 推奨モデル | 軽量フォールバック | コンテキスト上限 |
  |---|---|---|---|---|
  | `Light`（軽量） | 内蔵 GPU / VRAM 4GB / CPU | `qwen3:4b` | `qwen3:1.7b` | 4,096 文字 |
  | `Standard`（標準） | VRAM 8GB GPU（推奨） | `qwen3:8b` | `qwen3:4b` | 8,192 文字 |
  | `Enhanced`（高性能） | VRAM 16GB+ GPU | `qwen3:14b` | `qwen3:8b` | 16,384 文字 |
- **章からの設定自動抽出＆レビューボックス**：単章または範囲指定の一括抽出（進捗表示・一時停止／再開・即時キャンセル対応）。新キャラ・既存キャラの追記・新関係・新設定を構造化抽出し、原文ジャンプ・非破壊マージ・多段階 Undo に対応。
- **創作相談プリセット**：プロット展開、キャラ整合性確認、伏線アイデア、ネーミング支援の 4 プリセットを搭載し、AI の回答を任意の設定フォルダへワンクリック保存可能。
- **キャラ／シーン画像生成プロンプト作成**：キャラ設定・3 階層マップ地点・設定カード・本文選択箇所から、日本語／中国語描写＋英語ポジティブ／ネガティブプロンプト（SD / ComfyUI / Midjourney `--ar` 対応）＋一貫性アンカーを生成（6 種の画風＆6 種の構図プリセット）。
- **AI 漫画・動画コンテ台本ワークベンチ**：章や選択範囲を 9 項目（カット番号・ショットサイズ・カメラワーク・画面描写・動作表情・セリフ・ナレーション・SE/BGM・目安秒数）のコンテに自動分解。カード／表の 2 ビュー編集、1 カットごとの画像プロンプト生成、設定資料集への保存、`.txt` / `.csv` 出力に対応。
- **AI マップ生成・Ask-Book (RAG)・設定整合性チェック**：空間プランニング JSON とプロシージャル地形生成の連携、Bigram BM25＋埋め込み検索による出典ジャンプ付き Q&A、章単位／全巻の設定矛盾チェックを搭載。
- **標準化 AI スキル＆単一作品データ出力**：6 種の `Skills/<id>/SKILL.md` をゼロ依存で読み込む `AiSkillRegistry` に加え、確定済み設定を ShareGPT / Alpaca JSONL と Ollama `Modelfile` テンプレートとして出力可能（Unsloth / LLaMA-Factory での外部微調整に対応）。

### 🚀 7. v3.0 拡張機能（第 12〜15 段階）
- **マルチ AI プロバイダ統一制御**：ローカル Ollama に加え、`OpenAI Compatible` / `DeepSeek` / `Gemini API` / `Codex CLI` / `Gemini CLI` に対応。API キーは Win32 DPAPI で暗号化保存し、右パネルから即時切替可能。
- **巻・章の 2 階層構成＆章アウトライン**：巻の追加・削除・移動、巻をまたぐ章並び替え、文字数集計、本文を汚さない分割アウトライン＆ビートボード、巻構造を保持した TXT 入出力。
- **検索置換・スナップショット・執筆統計**：本文限定の正規表現検索置換（500ms タイムアウト・Undo 対応）、作品外 `Snapshots/` 履歴と LCS 左右差分比較、正方向のみの執筆統計・連続日数・集中タイマー。
- **グローバル年表＆キャラ進化**：年表イベントとキャラ勢力／関係の段階的変化を管理し、**年表 ↔ 3 階層マップ ↔ 本文** の 3 方向ジャンプおよび相関図スライダー再生を実現。
- **日中バイリンガル技術アーカイブ**：技術構成と全ソースファイル役割一覧は [docs/TECHNICAL_ARCHIVE_ZH_JA.md](docs/TECHNICAL_ARCHIVE_ZH_JA.md) を参照してください。

---

## ⚙️ ローカル AI（Ollama）の 3 ステップ導入

1. [Ollama](https://ollama.com/) をインストールします。
2. ターミナルでお使いの VRAM に合ったモデルを取得します（例：8GB VRAM 標準構成）：
   ```powershell
   ollama pull qwen3:8b
   ```
3. Novelsoul を開き、右パネルの **「AI 設定」** から **「ハードウェア検出して推奨設定を適用」** → **「接続テスト」** をクリックすれば完了です。

---

## 🛠️ 開発者向け：ソースからのビルド＆自動テスト

### 動作要件
- Windows 10 / 11（x64）
- [.NET 10 SDK](https://dotnet.microsoft.com/)（Windows Desktop Workload を含む）

### ビルド＆パッケージ作成

```cmd
# ビルド・コアテスト実行・App\Novelsoul.exe への発行を一括実行
build-and-publish.cmd

# インストール不要の単一ファイル・ポータブル ZIP (dist\Novelsoul-win-x64-portable.zip) を作成
pack-portable.cmd

# 直接起動
dotnet run --project src/Novelsoul/Novelsoul.csproj -c Release
```

### 自動テストの実行

```powershell
dotnet build src/NovelsoulChecks/NovelsoulChecks.csproj -c Release
src\NovelsoulChecks\bin\Release\net10.0\NovelsoulChecks.exe

dotnet build src/NovelsoulWindowChecks/NovelsoulWindowChecks.csproj -c Release
src\NovelsoulWindowChecks\bin\Release\net10.0-windows\NovelsoulWindowChecks.exe
```

現在のテスト基準：`NovelsoulChecks` **567 PASS / 0 FAIL**、`NovelsoulWindowChecks` **471 PASS / 0 FAIL**。

---

## 謝辞（Acknowledgments）

以下の素晴らしいオープンソースプロジェクトのワークフローおよび UI 思想を参考にしています（設計思想の参考のみであり、ソースコードの流用や実行時の外部依存はありません）：

- [novelWriter](https://github.com/saga-soft/novelWriter) — 章構成およびクロスリファレンス設計の参考
- [Tiled](https://github.com/mapeditor/tiled) — 地形レイヤー・オブジェクトレイヤー・カスタム属性の参考
- [Nodify](https://github.com/miroiu/nodify) — ノードグラフ操作体験の参考
- [Achilng/floral-notepaper](https://github.com/Achilng/floral-notepaper) — 最前面付箋ウィンドウおよびクイックメモ体験の着想参考
- [Ollama](https://github.com/ollama/ollama) — ローカル LLM ストリーミング API・構造化出力プロトコル
- [instructor](https://github.com/567-labs/instructor) / [SillyTavern](https://github.com/SillyTavern/SillyTavern) / [graphiti](https://github.com/getzep/graphiti) — 構造化リトライ、キーワード予算制御、時系列ベースラインの設計参考
- [LLaMA-Factory](https://github.com/hiyouga/LLaMA-Factory) / [Unsloth](https://github.com/unslothai/unsloth) — ShareGPT / Alpaca JSONL 学習データ形式の準拠参考

---

## ライセンス

本プロジェクトは [MIT License](LICENSE) の下で公開されています。
