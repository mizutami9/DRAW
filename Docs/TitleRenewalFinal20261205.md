# NICO DRAW タイトル刷新・最終報告

2026年12月5日。復元基準: `6ebd00f42d638ddf7a2550f93669b808bd927be4`。

## 1. 画面

- [全言語・操作状態・解像度別ギャラリー](../Artifacts/TitleRenewal20261205/final/index.html)
- [日本語タイトル](../Artifacts/TitleRenewal20261205/final/ja-initial-1920x1080.png)
- [英語タイトル](../Artifacts/TitleRenewal20261205/final/en-initial-1920x1080.png)
- [Windows実行版の操作記録](../Artifacts/TitleRenewal20261205/windows/native-review.json)
- [Windows版からLOCAL PLAYを選んだ後の画面](../Artifacts/TitleRenewal20261205/windows/windows-local-transition.png)

コンセプト画像そのものは使用していない。実ボタン、個別素材、実ゲームオブジェクトを組み合わせた。

## 2. 変更ファイル・シーン・Prefab

主要な新規ファイル:

- `Assets/Scripts/TitleSketchbookController.cs`: 配置、カメラ、入力フォーカス、言語切替、参加表示。
- `Assets/Scripts/TitleSketchbookAssets.cs`: 素材キャッシュとボタン状態表現。
- `Assets/Scripts/TitlePlaygroundDirector.cs`: 独立した放置デモ、安全復帰、練習用スター。
- `Assets/Resources/UI/TitleRenewal/`: ボタンPNG、リングPNG、UIシェーダーとmeta。
- `Assets/Editor/TitleRenewalReviewExporter.cs`: Editor限定の操作・画像検証。
- `Tools/Localization/TitleRenewalTranslations.json`、`Tools/CreateTitleRenewalReview.py`。

既存の `DoodleUiDirector`、`StageLoader`、`StageManager`、`LocalCoopSessionManager`、`UIManager`、`DrawManager`、31言語JSON、`TitleInputRegression` を変更した。`DrawManager` は実キャンバス範囲の読み取り専用プロパティだけを追加。

`GameScene.unity`、既存Prefab、通常ステージJSON、通信プロトコル、製品ビルド設定は変更していない。既存タイトルを開くと必要なUI・コンポーネントを実行時生成する。

## 3. 調査・実装方法と理由

`StageManager.EnterTitle` → `StageLoader.ShowTitlePlayground`、5個の既存 `TitleButtonCommand`、ローカル参加、描画・保存、31言語表示の経路を調査して再利用した。新しいゲーム開始・ロビー・保存システムで置換していない。

| 要素 | 方法と理由 |
| --- | --- |
| 背景 | 既存Notebook Paperを使い、タイトル中のみ濃い鉛筆模様を抑えて復元。左UIの紙色・罫線も合わせる。 |
| ロゴ | 既存PNGの透明余白をSprite範囲で除去。画像比率を維持。 |
| ボタン | 生成した独立PNGを9スライス。紙色を中立化するUIシェーダーで淡い配色。文字・アイコン・入力は独立。旧テーマのCanvasRenderer着色も解除。 |
| 状態表現 | 通常、ホバー、キーボード／パッド選択、押下、無効を色・矢印・短い拡縮で区別。 |
| 文字 | 既存UI.Text、LocalizationManager、言語別フォント、アラビア語整形を使用。発売直前のTMP置換による回帰を避けた。文字の画像焼き込みなし。 |
| プレイ領域 | 既存メインカメラ・物理境界と、左41.5%の不透明UI。追加カメラ／RenderTextureを製品機能に導入しない。 |
| 放置演出 | 実BodyBuilder、描画データ、能力計算、移動処理を使用。簡単な行動パターンと安全復帰で安定性を優先。 |

## 4. 再利用素材

既存 `Assets/Art/UI/NICO_DROW.png`、CrayonSetの雲・山・草・花・星・鉛筆、床・木箱・ジャンプ台の絵と物理処理、既存アイコン、Yomogiと多言語フォント、タイトルBGM・操作SEを再利用した。旧タイトルの大きな外枠は新タイトルでは隠し、他画面では維持する。

## 5. 新規生成・加工素材

新規生成は `button-paper-v1.png`（2172×724、透過）と `binding-loop-v1.png`（1024×1536、透過）の2点。原PNGを保持し、余白はSprite範囲で除去。非可逆圧縮・ミップマップなし。ロゴ画像自体は書き換えていない。

実プロンプトと用途: [ボタン素材記録](TitleRenewalAssets20261205.md)、[リング素材記録](TitleBindingAsset20261205.md)。

## 6. 右側エリア・入力仕様

- 幅16の地面、高さの違う2足場、木箱2個、実ジャンプ台1個、練習用スター。
- 実プレイヤーは現在の保存済み描画を使用。3人の独立デモ役は長い脚・小さい胴、大きい胴、長い腕を通常の描画／能力生成で作る。描線は実キャンバス範囲・800 INK以内。
- デモ役は参加人数・保存・オンライン・キャンペーン・実績に含めない。生成前後に描画状態を復元。2人目の参加で同色のデモ役を隠す。
- 初期状態はキャラクター操作。キーボードEscape／参加済みP1のSTARTでメニューへ切替。メニュー中はプレイヤーとデモの操作を抑制。
- 未参加デバイスのEnter／START参加をメニュー決定より優先し、参加直後のメニュー暴発を防ぐ。マウスは実ボタンを選択。
- 既存仕様どおりローカル最大2人、オンライン最大4人。2人参加中の共有DRAWは無効表示と理由通知。既存の参加・離脱、変更、持ち上げ・投げを維持。
- 場外や物理の崩れは安全位置へ復帰。タイトルを離れるとデモ役を破棄し通常カメラを復元。

## 7. 動作・視覚検証

隔離Unity 6000.1.2f1で実シーンを起動。画像を確認して、透明余白、素材インポート解像度、外枠、紙の濃さ、描線範囲、旧ボタン着色を修正した。元の作業中Editorは終了していない。

- `TitleRenewalReviewExporter`: 参加・2人上限・離脱、実移動／ジャンプ、メニューフォーカス、DRAWと取消、設定、終了確認、LOCAL／ONLINEへの既存遷移、通常ステージから戻る際の重複生成防止など36項目。初回合格は `review5/review.json`。最終色調整後は `final/review.json` を正とする。
- 全31言語を1920×1080で撮影。指定5解像度（1920×1080、2560×1440、1280×720、1920×1200、2560×1080）は日本語・英語・ドイツ語で撮影。文字欠落・領域超過を自動検査し、日英・アラビア語などを目視確認。31言語×5解像度の155通りを全撮影したという意味ではない。
- `TitleInputRegression`: 27項目合格。実Unityフレームのコルーチンで仮想Input Systemデバイスを操作し、参加入力とメニュー確定の競合、P2離脱、通常ステージ入力などを確認。
- ローカライズ表: 1221 ID×31言語の整合検査合格。
- 既存 `StageCameraPolishRegression` のカメラ・ステージ・跳弾・時間制限・モニター検査を実施。
- Windows検証用EXEを作成。初回名前登録後の新タイトルでOSキーボードの移動・ジャンプ、マウスのLOCAL PLAY→ステージ選択を撮影し目視確認。
- Windows版は隔離会社名の検証プロファイル。Steamが旧インストール版へ起動し直すことを避ける開発用 `steam_appid.txt` は検証フォルダー限定。配布物へ追加する変更ではない。

ログ: `.tmp/title-renewal-20261205/` の `final.log`、`input-regression.log`、`windows-build.log`、`windows-player.log`、`compile.log`。最終画像・検査一覧・問題一覧はギャラリー付属JSONに記録。

## 8. 未解決・検証の範囲

上記タイトル検証の範囲で重大な既知不具合はない。物理Xbox／PlayStationパッド、Steam Deck、別PC実回線のオンラインロビーは今回再検証していない。仮想パッド合格は実ハード・実回線の保証ではない。31言語すべての母語話者による文体校正も未実施。

## 9. 人間の作業・配布状況

素材追加や手動シーン配置は不要。発売前の実物パッドとオンライン接続の短い確認は推奨する。今回のタイトル変更はSteamへアップロード・公開していない。この変更のコミット／プッシュも未実施。

## 10. 復元

復元基準を別フォルダーで開くと、現在の作業を失わず旧タイトルを確認できる。

```text
git worktree add C:/workSpace/PICO-title-before 6ebd00f42d638ddf7a2550f93669b808bd927be4
```

現在の作業へ `reset --hard` や一括cleanを行わない。SDK更新・素材研究など別作業の変更が存在するため、現在のフォルダーへ戻す場合はタイトル変更を保存してから、上記の関連ファイルだけを対象にする。
