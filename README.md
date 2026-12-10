<div align="center">

<img src="assets/icon.png" width="128" height="128" alt="Markle Icon" />

# Markle (マークル)

**軽快に起動し、DocBase 水準の操作性で快適に執筆・閲覧できる Windows 向けネイティブ Markdown エディター & ビューアー**

[![Release](https://img.shields.io/badge/Release-v1.1.0-238636?style=flat-square)](https://github.com/777Labs/Markle/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=flat-square)](https://github.com/777Labs/Markle)
[![License](https://img.shields.io/badge/License-Freeware-blue?style=flat-square)](LICENSE)

[📥 最新版をダウンロード (Releases)](https://github.com/777Labs/Markle/releases/latest)

</div>

---

## 📸 スクリーンショット

![Markle Screenshot](assets/screenshot.png)

---

## ✨ 主な特徴

- 🚀 **超高速・軽量起動 ＆ インメモリ非同期レンダリング**:
  - インストール版に加えて展開するだけで使えるポータブル版を用意。単一実行ファイル（`Markle.exe`）で即座に起動します。
  - インメモリ RTF 生成とバックグラウンド処理により、数千行のドキュメントでも引っかかりゼロでリアルタイム描画。編集中もスクロール位置を完全に維持します。
- 🖥️ **完全ネイティブ UI（ブラウザエンジン非依存）**:
  - WebView2 や Chromium 等の外部エンジンに依存せず、純粋な Windows コントロール（.NET 8 WinForms）で構築。省メモリかつ軽快に動作します。
- 📑 **フレキシブルな 3 ペイン構成 ＆ 双方向シンクロスクロール**:
  - ツールバーの「**目次**」「**編集**」「**プレビュー**」ボタンで各ペインの表示／非表示を個別に切り替え（現在の表示状態をアクティブ色で点灯表示）。
  - 目次幅と編集／プレビュー分割幅はドラッグ操作で即時保存され、再起動後も維持されます。
  - エディターとプレビューのスクロール位置を双方向に自動同期。
- 📊 **表現力豊かな Markdown レンダリング**:
  - **ネイティブ表（テーブル）**: RTF ネイティブテーブル機構により日本語混在でも 1px のズレもなく描画。セル内装飾や列アライメントに対応。
  - **一体型コードブロック**: 外周枠線・左上言語ラベル・等幅フォント（`Cascadia Mono`）・簡易シンタックスハイライトに対応し、ウィンドウ幅へリアルタイム追従。
  - **角丸インラインコード ＆ ベースライン調整**: 本文と綺麗に揃う角丸ピルバッジを採用（テーブル内でも専用背景色で視認性よく表示）。
  - **豊富な記法**: 見出し（`h1`〜`h6`）、ネストされた箇条書き／番号リスト、タスクリスト（`- [ ]` / `- [x]`）、GitHub アラート（`> [!NOTE]`, `[!TIP]`, `[!IMPORTANT]`, `[!WARNING]`, `[!CAUTION]`）、クリック可能な `[ラベル](URL)` リンクに対応。
- ✍️ **DocBase 風の快適な執筆アシスト ＆ 文書内検索・置換**:
  - `Ctrl+F` / `Ctrl+H` による文書内検索・置換（大文字／小文字区別、件数表示、`F3` / `Shift+F3` 移動）。
  - 装飾ショートカット（`Ctrl+B` 太字 / `Ctrl+I` 斜体 / `Ctrl+E` インラインコード / `Ctrl+K` リンク / `Ctrl+Shift+C` コードブロック）、リスト・引用の `Enter` 自動継続、`Tab` / `Shift+Tab` インデント、右端折り返しトグル（デフォルト ON、`Alt+Z`）。
- 🎨 **テーマ・フォント・ズームの自在なカスタマイズ**:
  - **ライト / ダーク / システム依存（OS 連動）** テーマ（Windows タイトルバー色も連動）。
  - PC 内の任意フォント選択、および `Ctrl + マウスホイール` やステータスバーでの 50%〜300% 同期ズーム。
- 🔄 **ファイル操作の利便性と安心設計**:
  - 外部エディター等によるファイル更新の自動検知＆リロード（未保存編集がある場合は確認ダイアログ表示）。
  - 最近開いたファイル履歴（「**履歴**」ボタン）、改行コード（CRLF / LF）および文字コード（UTF-8 / UTF-8 BOM / Shift-JIS）の保持、ウィンドウ全体へのドラッグ＆ドロップ対応。

---

## 📥 ダウンロードと使い方

[**Releases**](https://github.com/777Labs/Markle/releases) ページから、利用スタイルに合わせてどちらか一方をダウンロードしてください。

### 1. インストール版（標準利用におすすめ）
1. `Markle_Setup_v1.1.0.exe` をダウンロードして実行します。
2. 画面の案内に従ってインストールを完了してください（標準インストール先: `C:\Program Files\777Labs\Markle`）。
3. スタートメニュー（`777Labs\Markle`）またはデスクトップショートカットから起動できます。

### 2. ポータブル版（USB 持ち運び・インストール不要）
1. `Markle_Portable_v1.1.0.zip` をダウンロードし、お好みのフォルダーへ展開（解凍）します。
2. 展開されたフォルダー内の `Markle.exe` をダブルクリックして起動します。
   - ※ 設定・履歴ファイルは `%LocalAppData%\777Labs\Markle\` に保存されます。

---

> [!IMPORTANT]
> ### 🛡️ Windows SmartScreen 警告が出た場合
> インターネットから新しくダウンロードしたアプリを初めて起動する際、Windows によって「**Windows によって PC が保護されました**」という青い画面が表示される場合があります。
>
> これは個人開発のフリーソフトにおいてデジタル署名が未知であるために表示される標準的なセキュリティ確認画面です。以下の手順でそのまま起動できます：
> 1. 画面内の「**詳細情報**」リンクをクリックします。
> 2. 右下に表示される「**実行**」ボタンをクリックします。
> （一度実行を許可すれば、次回以降はこの画面は表示されなくなります）

---

## ⌨️ 主なショートカットキー

| ショートカット | 機能 |
| :--- | :--- |
| `Ctrl + N` | 新規作成 |
| `Ctrl + O` | ファイルを開く |
| `Ctrl + S` | 上書き保存 |
| `Ctrl + Shift + S` | 名前を付けて保存 |
| `Ctrl + 1` / `Ctrl + 2` / `Ctrl + 3` | 分割表示 / 編集のみ / プレビューのみ |
| `F10` | 分割表示 / プレビューのみのトグル切替 |
| `Ctrl + Shift + T` | 目次（TOC）パネルの表示切替 |
| `Alt + Z` | エディター右端折り返しの切替 |
| `Ctrl + F` / `Ctrl + H` | 文書内検索 / 置換バーを開く |
| `F3` / `Shift + F3` | 次の一致 / 前の一致へ移動 |
| `Ctrl + B` / `Ctrl + I` / `Ctrl + E` | 太字 / 斜体 / インラインコードの切り替え |
| `Ctrl + K` / `Ctrl + Shift + C` | リンク挿入 / コードブロック挿入 |
| `Enter` / `Tab` / `Shift + Tab` | リスト・引用の自動継続 / インデント増減 |
| `Ctrl + マウスホイール` / `Ctrl + +` / `-` / `0` | 表示倍率の拡大・縮小・リセット |

---

## 💻 動作環境

- **OS**: Windows 10 (64-bit) / Windows 11 (64-bit)
- **ランタイム**: 不要（必要な実行エンジンが `Markle.exe` に内包されているため、追加の .NET インストールは不要です）

---

## 🛠️ ビルド手順 (開発者向け)

本プロジェクトをソースコードからビルドする場合は、**.NET 8 SDK**（およびインストーラー生成を行う場合は **Inno Setup 6 / 7**）が必要です。

### 一括ビルド・パッケージング（推奨）
ルート直下の `build.bat` を実行すると、Release ビルド・自己完結型単一 EXE 発行・インストーラー生成・ポータブル ZIP 生成までを一括実行し、`dist\` へ出力します。

```cmd
build.bat
```

### 手動での単一実行ファイル発行例
```powershell
dotnet publish .\Markle.Windows\Markle.Windows.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:IncludeAllContentForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  -o .\publish
```

---

## 📄 利用規約・ライセンス

本ソフトウェアは **無料（フリーウェア）** として提供されています。個人利用・商用利用を問わず、どなたでも無償でご利用いただけます。
詳細については [LICENSE](LICENSE) をご確認ください。

---

## 👤 作者 / お問い合わせ

- **開発元**: 777Labs
- **GitHub**: [https://github.com/777Labs](https://github.com/777Labs)
- **不具合報告・ご要望**: [GitHub Issues](https://github.com/777Labs/Markle/issues)
