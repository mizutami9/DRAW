# UI：色彩・背景・マルチ左メニューの修正

確認用画像は [Unity実画面一覧](../Artifacts/TitleRenewal20261205/colorful-ui-final/index.html) に保存。

## 対応

- ステージ選択：WORLD別に緑・青・紫・オレンジ・ピンクの輪郭、見出し、淡い面色を設定。各ステージ固有のボタン色と鍵・チェックは維持。
- 背景：既存の独立したクレヨンPNGを再利用し、太陽、虹、雲、木、草花、蝶、星、ノートのリングを配置。文字や操作部分には重ねない。
- DRAW：道具トレイとプリセットの間に余白を確保し、戻るボタンも調整。描画キャンバスの外側に小さな落書きを追加。
- OPTION：枠とロゴの間に余白を作り、リセット・戻るを枠内へ移動。設定行の間隔とアイコン・文字の距離を整理。青・黄・ピンクの役割別配色と背景装飾を追加。
- マルチ：入口、ルーム、作成、参加、ロビーの操作を左約40%に集約。右側はタイトルと同じミニステージを表示。既存の画面階層、Buttonコールバック、接続処理、入力欄を維持。
- ステージ内DRAW：従来のゲーム内ライブプレビュー、描画中の移動停止、開閉、プレビュー同期を維持。実際のゲームパッド入力で確定前にプレビューの線が更新されることを確認。
- ステージ内の部位タブが重ならないよう、タイトル用の狭い間隔を持ち込まず、従来の間隔に戻した。

## 実装・素材

画像を一枚のUIとして貼り付けず、既存の文字・Button・入力欄を動的に配置。新たなキャッチコピーや文言は追加していない。

既存の紙ボタン画像から、輪郭だけをWORLD色に変更する専用UI Shaderを追加。共通のタイトルMaterialは変更しない。背景用の専用UI Shaderでは、既存画像の筆跡を維持した色調整と、古いマゼンタ背景素材の透過表示を行う。元のPNGは変更しない。

主な新規ファイル：

- `Assets/Scripts/SketchbookUiPilot.ColorfulArt.cs`
- `Assets/Scripts/SketchbookUiPilot.Multi.cs`
- `Assets/Resources/UI/SketchbookPilot/ColorPaper.shader`
- `Assets/Resources/UI/SketchbookPilot/Illustration.shader`
- `Tools/CreateColorfulUiGallery.py`

既存の `SketchbookUiPilot.cs`、Drawing、CompactDrawing、StageSelect、OtherScreensを調整。描画データ、保存形式、物理、ステージデータ、通信形式は変更していない。

## 検証

作業中のUnity Editorは停止せず、隔離したUnityプロジェクトで確認。

- `colorful-ui-final/review.json`：708項目・59枚・issues 0。DRAW全31言語、全5種族、5解像度、分割描画、マルチ各画面を確認。文字欠けの自動検出0件。
- リセット・戻るがOPTIONの枠内にあること、ロゴと枠の間に隙間があること、プリセットと道具トレイが重ならないことを検証。
- ライブプレビューの線データが描画入力で変更されることと、画面のキャンバス・能力表示の間にプレビューが収まることを検証。
- ライブプレビューの撮影では、バッチ実行の手動RenderがLateUpdateより前に走るため、撮影専用処理で本来の描画カメラ更新後の状態を再現。製品のカメラロジックは変更していない。
- `colorful-ui-languages`：OPTIONとマルチの作成・参加を全31言語で表示。64項目・93枚・issues 0、文字欠けの自動検出0件。
- `colorful-stage-final`：ページ番号付近の装飾を整理し、黄色のページ送りボタンに調整した後、3ページ・全31言語・5解像度を再確認。最終画像と追加レポートを一覧へ統合。

マルチの画像はオフライン表示確認。Steam/EOSでの実接続、実機コントローラーによる操作、GPU負荷計測、翻訳のネイティブ校閲は今回未実施。

## 適用と復元

引き続きEditor上の試験適用。`Settings.asset` の `enableInPlayerBuilds` は0のまま。Steamアップロード、コミット、プッシュは行っていない。

`stageSelect`・`characterDrawing`・`otherScreens` の対応フラグをOFFにしてPlay Modeを開始し直すと、従来の表示へ戻せる。
