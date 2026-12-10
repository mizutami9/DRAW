# Steam製品版更新記録

## 2026-12-07 更新

- 製品版 App **5090120** / Depot **5090121** / **default**
- 新しい Build ID: **27191461**（直前: **27182085**）
- Depot manifest: **2121551974937209564**
- SteamCMDのアップロード成功と、Steamworksのdefault行が27191461であることを確認済み。

ロビーのキーボード操作、8-1の落下床数、8-3の人数別開始エリア、11-3の銃・ライト各2個と2灯照明・敵出現方向・案内矢印、12-1の参加側箱破壊、12-2/12-3の人数別目標、13-2の種族制限と敵、13-3の3段階撃破条件、14-1の時間制限撤廃、14-3のドア、参加側のクリア保存を収録した。

IL2CPP・非Development。配布前検査に合格し、全45ステージと31言語を含む79 JSONが現行ソースと一致することを確認した。デバッグ用シーンオブジェクト4件を除去し、全クリアボタンと録画コンポーネントが製品メタデータにないことを確認した。Unityの129項目と既存のモニター・コイン回帰試験は成功。Steam/EOS実回線の2台テストは今回実施していない。

証跡: `.tmp/release-20261207/` の `source-snapshot.json`、`unity-product.log`、`release-verification.json`、`steam-upload.log`、`steam-live-verification.json`。直前の27182085へSteamworksから戻せる。

## 最新の追加更新

- 製品版 App **5090120** / Depot **5090121** / **default**
- 新しい Build ID: **27182085**（直前: **27176308**）
- Depot manifest: **5853311783845884816**
- SteamCMDのアップロード成功と、Steamworksのdefault行が27182085であることを確認済み。

キャラ追加時の初期描画と能力・インク上限、DRAWの選択部位表示、滑らかなグループカメラ、3-2の中間足場と描き直しゾーン、OPTIONの小さいリセットボタン、全ステージの銃・バズーカ落下復活を含む。

IL2CPP・非Development・追加defineはNICO_DRAW_STEAMのみ。配布前検査に合格し、全45ステージと全31言語を含む79 JSONの内容が現行ソースと一致することを確認した。デバッグ用シーンオブジェクト4件を除去し、全クリアボタンとAI録画コンポーネントが製品メタデータにないことを確認した。今回、新たな2台のSteam実機テストは実施していない。

証跡は `.tmp/release-20261206-latest/` の `unity-product.log`、`release-verification.json`、`steam-upload.log`、`steam-live-verification.json`。Steamworksのビルド管理から27176308をdefaultへ戻せる。

## 先行更新の記録

- 製品版 App ID: **5090120** / Depot: **5090121**
- ブランチ: **default**
- 新しい Build ID: **27176308**
- 直前の Build ID: **27118126**
- Depot manifest: **7367293313330622570**

SteamCMDのアップロード成功ログと、Steamworksのdefault行が27176308を指すことを確認した。ストアの発売状態は変更していない。

## 成果物と検証

成果物は `D:/CodexBuildWorkspace/PICO/steam-product-20261206/Builds/NICO DRAW Steam Product`。

- `BuildWindowsSteamProduct` によるIL2CPP・非Development製品版。追加defineは `NICO_DRAW_STEAM` のみ。
- 配布用バリデーター成功。App/Depot、Steam/EOSランタイム、秘密鍵混入、デバッグ設定、Mono DLLがないことを確認。
- デバッグ用シーンオブジェクト4件除外。製品メタデータにデバッグ全クリア機能なし。
- 全45ステージと現行ローカライズJSONを含む79個のJSONについて、成果物内の内容が現行ソースと一致。
- 最新UIと地形表現のコードが含まれること、通常ビルドでもUIテーマが有効であることを確認。
- 31言語・1,221文言IDの構造検証成功。タイトルの英語共通表示はユーザー指定として検証許可リストにも反映。
- 先行するUnity操作検証は300項目成功・問題0件。今回の更新で新たな2台のSteam実接続テストは実施していない。

Cドライブの空き不足を避け、専用のDドライブコピーでビルドした。検証済み隔離プロジェクトの素材・パッケージキャッシュを再利用し、IL2CPP生成物とSteamPipe作業出力はD上に配置。元の起動中Unityと通常の保存データは操作していない。

## 証跡

- `.tmp/release-20261206/unity-product.log`
- `.tmp/release-20261206/localization-validation.log`
- `.tmp/release-20261206/release-verification.json`（成果物SHA-256を含む）
- `.tmp/release-20261206/steam-upload.log`
- `.tmp/release-20261206/steam-live-verification.json`
- `Artifacts/TitleRenewal20261205/ui-followup-final/index.html`

必要ならSteamworksのビルド管理から、直前の27118126をdefaultに戻せる。Gitのコミット・プッシュは今回実施していない。
