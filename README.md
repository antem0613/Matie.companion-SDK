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
- Git（Package Manager が Git の URL からパッケージを取得するため。PATH の通った `git` が要ります）
- このリポジトリを読む権限（非公開のリポジトリです。Git が GitHub にログインできる状態にしておいてください）

## インストール

SDK は UPM（Unity Package Manager）のパッケージとして、Git の URL から入れます。Unity 6000.5.9f1 の URP のプロジェクトに入れてください。

### 1. SDK のパッケージを入れる

**Window › Package Manager** の **＋ › Install package from git URL...** で、次の 2 つを **この順に** 入れます（CompanionSDK は CoreSDK を使います。Git の URL のパッケージは依存を自動で入れないため、両方入れる必要があります）。

CoreSDK:

```
https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-coresdk#main
```

CompanionSDK:

```
https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk#main
```

`Packages/manifest.json` の `dependencies` に直接書いても入れられます。

```json
"com.antem0613.matie-coresdk": "https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-coresdk#main",
```

```json
"com.antem0613.matie-companionsdk": "https://github.com/antem0613/Matie.companion-SDK.git?path=/MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk#main"
```

メニューに **Matie.companion** が出ていれば、入っています。

### 2. アプリとそろえるパッケージを入れる

作ったキャラクターをアプリと同じ見た目にするため、次のパッケージをアプリと同じバージョンで入れます。`Packages/manifest.json` の `dependencies` に足してください。すでに入っているものは、このバージョンに合わせてください。

```json
"com.unity.render-pipelines.universal": "17.5.0",
"com.vrmc.gltf": "https://github.com/vrm-c/UniVRM.git?path=/Packages/UniGLTF#v0.131.2",
"com.vrmc.vrm": "https://github.com/vrm-c/UniVRM.git?path=/Packages/VRM10#v0.131.2",
"com.hecomi.ulipsync": "https://github.com/hecomi/uLipSync.git#ece3272762f2148dd8d3e658ec04fcbd79d4d97e",
"jp.lilxyzw.liltoon": "https://github.com/lilxyzw/lilToon.git?path=Assets/lilToon#2.3.4"
```

- UniVRM（`com.vrmc.gltf`・`com.vrmc.vrm`）は、VRM のモデルを使うときに要ります。入っていると、VRM 用の機能が自動で有効になります
- lilToon は、lilToon のシェーダーを使うときに要ります。アプリで表示できるシェーダーは、URP の標準のシェーダーと lilToon です

### 更新する

URL の末尾の `#main` は、このリポジトリの main の最新を取ります。Package Manager で SDK のパッケージを選んで **Update** を押すと、最新にできます。CoreSDK と CompanionSDK は、両方とも更新してください。

特定のバージョンに固定したいときは、`#main` をコミットの ID に変えます（例: `#f52842e`）。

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
MatieCompanionSDK/              SDK を開発するための Unity のプロジェクト
  Packages/
    com.antem0613.matie-companionsdk/
    com.antem0613.matie-coresdk/
    com.antem0613.matie-wallpapersdk/
    manifest.json               アプリとそろえた依存のパッケージ
```

## サードパーティのライセンス

CompanionSDK に含むサードパーティのものは、[`Third Party Notices.md`](MatieCompanionSDK/Packages/com.antem0613.matie-companionsdk/Third%20Party%20Notices.md) にあります。
