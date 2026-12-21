# Matie SDK

[Matie](https://github.com/antem0613/Matie)（デスクトップのコンパニオンのアプリ）のキャラクターを作るための Unity のパッケージです。作ったキャラクターは、キャラクターのパッケージ（`.cmpn`）として出力し、アプリの設定から追加できます。

| パッケージ | バージョン | 内容 |
|---|---|---|
| `com.antem0613.matie-companionsdk`（Matie-CompanionSDK） | 0.5.0 | キャラクターを作って `.cmpn` に出力するエディター拡張と、プレイモードで動きを確かめるエミュレーター |
| `com.antem0613.matie-coresdk`（Matie-CoreSDK） | 0.5.0 | SDK とアプリで共有するライブラリ（キャラクターのデータ、呼びかけの言葉、`.cmpn` のマニフェストと検証）。CompanionSDK が使う |
| `com.antem0613.matie-wallpapersdk`（Matie-WallpaperSDK） | 0.1.0 | 壁紙を作るための SDK（準備中） |

## 必要なもの

- Windows
- **Unity 6000.5.9f1**（アプリと同じバージョン。違うバージョンで作ったキャラクターは、アプリが読み込みを断ります: `SDK-COMPAT-002`）
- Git（Unity の Package Manager が Git の URL からパッケージを取得するため）
- このリポジトリを読む権限（非公開のリポジトリです。Git が GitHub にログインできる状態にしておいてください）

## インストール

### A. SDK のプロジェクトを開く（おすすめ）

アプリとバージョンをそろえたパッケージ（URP・UniVRM・uLipSync・lilToon）が入ったプロジェクトを、そのまま使います。

1. このリポジトリをクローンする
   ```bat
   git clone https://github.com/antem0613/Matie.companion-SDK.git
   ```
2. Unity Hub の **Add** で、クローンしたフォルダの中の `MatieCompanionSDK` フォルダを開く（Unity のバージョンを聞かれたら 6000.5.9f1 を選ぶ）
3. メニューに **Matie.companion** が出ていれば完了

`Packages/manifest.json` のパッケージのバージョンは変えないでください。変えると、作ったキャラクターがアプリで正しく表示されないことがあります。

### B. 自分のプロジェクトに入れる

Unity 6000.5.9f1 の URP のプロジェクトに入れます。

1. **Window › Package Manager** の **＋ › Install package from git URL...** で、次の 2 つを **この順に** 入れる（CompanionSDK は CoreSDK を使います）
   ```
   https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-coresdk#main
   https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk#main
   ```
2. アプリと同じ表示にするため、次のパッケージもアプリと同じバージョンで入れる。`Packages/manifest.json` の `dependencies` に足しても入れられます
   ```json
   "com.unity.render-pipelines.universal": "17.5.0",
   "com.vrmc.gltf": "https://github.com/vrm-c/UniVRM.git?path=/Packages/UniGLTF#v0.131.2",
   "com.vrmc.vrm": "https://github.com/vrm-c/UniVRM.git?path=/Packages/VRM10#v0.131.2",
   "com.hecomi.ulipsync": "https://github.com/hecomi/uLipSync.git#ece3272762f2148dd8d3e658ec04fcbd79d4d97e",
   "jp.lilxyzw.liltoon": "https://github.com/lilxyzw/lilToon.git?path=Assets/lilToon#2.3.4"
   ```
   - UniVRM（`com.vrmc.vrm`）は、VRM のモデルを使うときに要ります。入っていると、VRM 用の機能が自動で有効になります
   - lilToon は、lilToon のシェーダーを使うときに要ります。アプリで表示できるシェーダーは、URP の標準のシェーダーと lilToon です

### 更新する

URL の末尾の `#main` は、このリポジトリの main の最新を取ります。Package Manager でパッケージを選んで **Update** を押すと、最新にできます（A のプロジェクトでは、`git pull` のあとに Unity に戻ると更新されます）。

## 使い方

| 内容 | 場所 |
|---|---|
| はじめての人向けのチュートリアル（モデルを置いてから、アプリに読み込むまで） | [`Documentation/tutorial.html`](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/Documentation/tutorial.html)（ダウンロードしてブラウザーで開く） |
| アニメーションの作り方 | [`Documentation/animation.html`](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/Documentation/animation.html) |
| エクスポーターとエミュレーターの操作 | [CompanionSDK の README](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/README.md) |
| 変更の履歴 | [CompanionSDK](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/CHANGELOG.md)・[CoreSDK](MatieCompanionSDK/Packages/com.antem0613.matie-coresdk/CHANGELOG.md) |

エクスポーターは、メニュー **Matie.companion › Matie-CompanionSDK** から開きます。

## リポジトリの構成

```
MatieCompanionSDK/              Unity のプロジェクト（パッケージを作って確かめる作業場所）
  Packages/
    com.antem0613.matie-companionsdk/
    com.antem0613.matie-coresdk/
    com.antem0613.matie-wallpapersdk/
    manifest.json               アプリとそろえた依存のパッケージ
```

追跡しているのは `Packages` の SDK のパッケージと `manifest.json`・`packages-lock.json` だけです。`Assets`・`ProjectSettings` などは、開いたときに Unity が作ります。

## サードパーティのライセンス

CompanionSDK に含むサードパーティのものは、[`Third Party Notices.md`](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/Third%20Party%20Notices.md) にあります。
