# Project ECLIPSE

現代の海戦をモチーフにしたリアルタイム対戦ゲームです。プレイヤーは **艦隊・潜水艦・航空機** のいずれかを担当し、敵部隊の撃破を目指します。オフライン（対AI）とオンライン対戦の両方に対応しています。

最終的な配信先は PC とスマートフォンのネイティブアプリです。現在は開発用のブラウザ（WebGL）版をターゲットにした **Unity 6 試作版** の段階です。モデル・効果音はすべてコードで生成した仮素材です。

## 試作版でできること

| 項目 | 内容 |
|---|---|
| 役割 | 艦隊（駆逐艦・護衛艦）／潜水艦／戦闘攻撃機。空いた役割は AI が担当 |
| 兵装 | 主砲（弾道計算）、対艦ミサイル（シースキミング）、対潜ロケット＋短魚雷、魚雷（音響ホーミング）、空対空/空対艦ミサイル、自動の艦対空ミサイルと近接防御火器、フレア |
| 探知 | レーダー／ソナー／目視。深く静かな潜水艦ほど見つかりにくく、魚雷を撃つと位置が露見しやすい。敵に見えていない情報はサーバーから送らない |
| 視点 | 追従、艦橋／潜望鏡／コックピット、戦術マップ、兵装追従（ミサイル・魚雷）、観戦。水中に入ると水中表現に切替 |
| 対戦 | オフライン（AI の強さ 3 段階）、オンライン（ルームコード方式、1 ルーム最大 12 人） |
| 操作 | PC：キーボード＋マウス、スマホ：仮想スティック＋タッチボタン |
| 勝敗 | 敵の全ユニット撃破。15 分経過時は残存戦力で判定 |

## 必要なもの

- **Unity 6**（6000.0 LTS 系。`Unity/ProjectSettings/ProjectVersion.txt` は 6000.0.47f1。近いバージョンで開いて問題ありません）
  - ビルドする場合は Unity Hub で WebGL / Windows / Android / iOS の Build Support モジュールを追加
- **.NET 8 SDK**（オンライン用サーバーとテストを動かす場合）

## はじめかた（Unity エディタ）

1. Unity Hub →「Add」→ このリポジトリの `Unity` フォルダを選んで開く
2. 初回のみ「新しい Input System を有効にしますか？」と聞かれたら **Yes**（No でも動きます。両方の入力方式に対応済み）
3. 初回読み込み後、自動で `Assets/ECLIPSE/Scenes/Main.unity` が作られビルド設定に登録されます（メニュー `ECLIPSE > プロジェクト初期設定` で手動実行も可）
4. ▶ Play。タイトル画面の背景では AI 同士の戦闘が進行しています
5. 「オフライン対戦（AI）」→ 所属・役割・AI の強さを選んで「出撃」

シーンやプレハブは使っていません。`Bootstrap` がどのシーンでも起動時に全オブジェクトをコードから組み立てます。

> 初めて Unity で開いた後、生成された `.meta` ファイルをコミットしてください（GUID を固定するため）。

## オンライン対戦

```bash
# サーバー起動（既定ポート 8787、ws://<host>:8787/ws）
dotnet run --project Server

# ヘルスチェック
curl http://localhost:8787/healthz
```

ゲーム側は「オンライン対戦」→ サーバー URL（既定 `ws://localhost:8787/ws`）→ 接続 →「ルームを作成」。表示されたルームコードを他のプレイヤーが入力して参加します。ホストが「作戦開始」を押すと試合が始まり、空き枠は AI が担当します。

WebGL ビルドをサーバーから配信する場合は、ビルド出力フォルダを `ECLIPSE_WEBGL_DIR` に指定します。ページと同じホストの `/ws` に自動で接続します。

```bash
ECLIPSE_WEBGL_DIR=Unity/Builds/WebGL dotnet run --project Server
# → http://localhost:8787/
```

Docker：`docker build -f Server/Dockerfile -t eclipse-server .`

## 操作方法（PC）

| 共通 | |
|---|---|
| マウス | 視点・照準（画面クリックで操作開始、Esc で解除） |
| 左クリック / Space | 発射 |
| 右クリック（押し続け） | 拡大（双眼鏡・潜望鏡ズーム） |
| ホイール | カメラ距離 |
| 1〜3 | 兵装選択 |
| T | 目標をロック固定／解除 |
| V | 視点切替（追従 → 艦橋/潜望鏡/コックピット → 戦術マップ） |
| M | 戦術マップ |
| C | 自分が撃ったミサイル・魚雷を追う |
| Tab | 観戦対象の切替（自分のユニットを失ったとき） |
| H | 操作説明 |

| 艦隊・潜水艦 | |
|---|---|
| W / S | 速力指令（後進全速〜全速の 7 段階テレグラフ） |
| A / D | 舵 |
| R / F | （潜水艦）深度を浅く／深く：浮上・潜望鏡深度・40〜200m |

| 航空機 | |
|---|---|
| マウス | 機体は照準方向へ自動で旋回 |
| W / S（Shift / Ctrl） | 推力 |
| A / D、↑ / ↓ | 手動ロール・ピッチ（押している間はマウス操縦より優先） |
| X | フレア |

スマホ：左下ドラッグで操艦・操縦、右側ドラッグで視点、画面のボタンで発射・兵装・ロック・視点・深度/推力・フレア。

## ビルド

Unity メニュー `ECLIPSE > ビルド` から WebGL / Windows / macOS / Android / iOS を出力できます（出力先は `Unity/Builds/`）。コマンドラインの例：

```bash
Unity -batchmode -quit -projectPath Unity -executeMethod Eclipse.EditorTools.EclipseSetup.BuildWebGL
```

## 開発

```bash
dotnet test Tests                    # 戦闘ロジックのテスト（AI 同士の 15 分戦闘を含む）
dotnet build Server                  # 専用サーバー
dotnet build tools/UnityCompileCheck # Unity クライアントのスクリプトを Unity なしでコンパイル確認
```

GitHub Actions（`.github/workflows/ci.yml`）で上の 3 つを自動実行します。

構成や設計判断は [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) を参照してください。

## ライセンスとクレジット

- UI フォント：M PLUS 1p（SIL Open Font License 1.1、`Unity/Assets/ECLIPSE/Resources/Fonts/OFL.txt`）
- ゲーム内のモデル・効果音・名称はすべてこのプロジェクトのオリジナル（コード生成）です
