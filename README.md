<div align="center">

<img src="assets/icon.png" width="128" height="128" alt="Markle Icon" />

# Markle (マークル)

**軽快に起動し、美しく快適に執筆・閲覧できる Windows 向けネイティブ Markdown エディター & ビューアー**

[![Release](https://img.shields.io/badge/Release-v1.0.0-238636?style=flat-square)](https://github.com/777Labs/Markle/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=flat-square)](https://github.com/777Labs/Markle)
[![License](https://img.shields.io/badge/License-Freeware-blue?style=flat-square)](LICENSE)

[📥 最新版をダウンロード (Releases)](https://github.com/777Labs/Markle/releases/latest)

</div>

---

## 📸 スクリーンショット

![Markle Screenshot](assets/screenshot.png)

---

## ✨ 主な特徴

- 🚀 **超高速・軽量起動**: 
  - インストール不要のポータブル設計。単一の実行ファイル（`Markle.exe`）だけで即座に起動します。
- 🖥️ **完全ネイティブ UI（ブラウザエンジン非依存）**:
  - WebView2 や Chromium 等の外部エンジンを使わず、純粋な Windows コントロール（.NET 8 WinForms）で構築。メモリ消費量を抑え、軽快に動作します。
- 📑 **2ペイン分割表示＆フレキシブルな表示モード**:
  - 左ペイン（エディター）と右ペイン（プレビュー）を同時に確認しながら編集できます。
  - スプリッターの分割位置は自動記憶されます。
  - `Ctrl+1`（分割表示）、`Ctrl+2`（エディターのみ）、`Ctrl+3`（プレビューのみ）、`F10`（分割／プレビュー切替）でワンタッチ切り替えが可能。
- 📊 **美しいネイティブ表（テーブル）表示**:
  - RTF ネイティブテーブル機構を採用。日本語と英数字が混在しても罫線が 1px もズレず、等幅セル配置や自動折り返し、装飾を綺麗に保持します。
- 🔖 **見出し目次（TOC）サイドバー**:
  - Markdown の見出し階層（`#`, `##`, `###`）を自動解析し、クリックするだけで目的の位置へスムーズにスクロール移動（`Ctrl+Shift+T` で開閉）。
- 📝 **文字数・単語数・行数のリアルタイムカウント**:
  - ステータスバーに現在の文字数・単語数・行数、および未保存状態（`*`）を常時表示。
- 🌓 **目に優しいダークテーマ**:
  - 長時間のドキュメント執筆やログ閲覧でも目が疲れにくいダークテーマデザイン。
- 📂 **ファイルのドラッグ＆ドロップ対応**:
  - ファイルを直接ウィンドウへドロップするだけで即座に開くことができます。

---

## 📥 ダウンロードと使い方

### 1. ダウンロード
右側の [**Releases**](https://github.com/777Labs/Markle/releases) ページから最新の `Markle-v1.0.0-win-x64.zip`（または `Markle.exe`）をダウンロードしてください。

### 2. 起動方法
1. ダウンロードした ZIP ファイルをお好みのフォルダーに展開（解凍）します。
2. 展開されたフォルダー内の `Markle.exe` をダブルクリックするだけで起動します。
   - ※ レジストリを使用しないポータブル仕様のため、USBメモリなどに入れて持ち運ぶことも可能です。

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
| `Ctrl + 1` | 分割表示（エディター＆プレビュー） |
| `Ctrl + 2` | エディターのみ表示 |
| `Ctrl + 3` | プレビューのみ表示 |
| `Ctrl + Shift + T` | 目次（TOC）パネルの表示切替 |
| `F10` | 分割表示／プレビューのみのトグル切替 |

---

## 💻 動作環境

- **OS**: Windows 10 (64-bit) / Windows 11 (64-bit)
- **ランタイム**: 不要（必要な実行エンジンが exe に内包されているため、追加の .NET インストールは不要です）

---

## 🛠️ ビルド手順

本プロジェクトをソースコードからビルドする場合は、.NET 8 SDK が必要です。

```powershell
# 自己完結型（単一実行ファイル）の発行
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
