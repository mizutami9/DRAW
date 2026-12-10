# UI試験実装の修正（2026-12-06）

今回の確認用一覧：
[Unity実画面ギャラリー](../Artifacts/TitleRenewal20261205/sketchbook-revision-final-check/index.html)

## 反映内容

- ステージ選択：既存のステージIDごとの色を再利用。未解放は灰色と鍵、クリア済みはチェックを維持。
- ページ送り：実際の `StageSelectPreviousPageButton` / `StageSelectNextPageButton` を下部へ移動。カードと重ならない位置へ整理。
- 使用キャラの見出しを非表示にし、必要な種族アイコンは維持。
- 背景：既存の草花、木、雲、蝶、星の透過PNGを余白に配置。ステージのテーマ図を隠さない濃度に調整。
- タイトルDRAW：ペン、消しゴム、太さ、パーツ消去、Undo、左右反転、全リセットを左下の黄色い道具トレイへ集約。プリセットは既存の位置・処理を維持。
- 下部のTAB等のヘルプ文字を非表示。操作そのものは削除しない。
- DRAW見出しと能力・インク・プリセットカードが再生成される原因を修正。レイアウトで親が移動した既存要素を検索して再利用する。
- ステージ内DRAW：既存のゲーム画面上のライブ描画、カメラ演出、プレビュー同期を維持し、紙と役割別ボタンの配色を揃える。
- 2人分割DRAW：タイトル用の配置を流用せず、各プレイヤーに独立したキャンバス・プレビュー・能力・インク・ツール領域を確保。論理描画座標は300×300のまま。
- マルチ入口、ルーム、作成、参加、ロビー：既存の下部パネルと遊べる背景を維持し、紙素材と役割別の色を適用。接続処理は変更しない。
- OPTION：個別の行枠を抑え、ノート1枚に整理。入力欄、スライダー、リセット・戻るの色を整理。名前ラベルとアイコンの重なりを修正。
- OPTIONの言語切替でも見出しを再利用する。

## 実装と素材

文字・ボタン・入力欄は既存のUnity UIを使用し、既存のコールバックとローカライズを維持した。タイトルの紙ボタンとMaterial、既存CrayonSetの個別PNGを再利用。今回のための新規画像生成や一枚絵のUIは使用していない。

共通の役割別配色は、確定が緑、接続・参加が青、編集・作成が黄、消去・退出がピンク、戻るがアイボリー、無効が灰色。選択・押下・無効の演出は共通の既存パイロット用コンポーネントで処理する。

描画の内部データ、インク・能力計算、セーブ形式、パズル・当たり判定、通信メッセージには変更を加えていない。ステージ内の描画オーバーレイは、分割時だけ新しい配置担当へ委譲し、従来の入力停止・開閉・プレビュー送信を維持している。

## 主な変更ファイル

- `Assets/Scripts/SketchbookUiPilot.cs`
- `Assets/Scripts/SketchbookUiPilot.StageSelect.cs`
- `Assets/Scripts/SketchbookUiPilot.Drawing.cs`
- `Assets/Scripts/SketchbookUiPilot.CompactDrawing.cs`（新規）
- `Assets/Scripts/SketchbookUiPilot.OtherScreens.cs`（新規）
- `Assets/Scripts/SketchbookUiPilotSettings.cs`
- `Assets/Resources/UI/SketchbookPilot/Settings.asset`
- `Assets/Scripts/DrawManager.cs`
- `Assets/Scripts/DrawScreenVisualPolisher.cs`
- `Assets/Scripts/StageDrawOverlay.cs`
- `Assets/Scripts/StageSelectVisualPolisher.cs`
- `Assets/Scripts/MultiMenuController.cs`
- `Assets/Scripts/OptionSettingsController.cs`
- `Assets/Scripts/DoodleUiDirector.cs`
- `Assets/Editor/SketchbookUiRevisionReview.cs`（検証専用）
- `Assets/Editor/SketchbookPilotReview.cs`（分割画面の撮影処理）
- `Tools/CreateUiRevisionGallery.py`

Prefab・シーンの保存構造を変更せず、既存ランタイムUIに試験用の表示を適用する。

## 検証記録

作業中のUnityを停止せず、`.tmp/release-candidate-unity` の隔離プロジェクトで実行。会社名をQA用へ一時変更して保存領域を分離し、終了後に設定を復元した。

- `sketchbook-revision-review/review.json`：全31言語のDRAW、5解像度のDRAW、ステージ3ページ、全5種族、ステージ内描画、マルチ各画面、分割描画を確認。issuesは0。`text-audit.txt` は空。
- `sketchbook-revision-final-check/review.json`：OPTIONの名前ラベル修正後の再確認。696項目、27枚、issuesは0。
- 分割画面：1920×1080、1280×720、2560×1080、1920×1200を撮影。各ツールが自分の描画領域内に収まり、主要ツール同士が重ならないことを確認。
- 2人目のゲームパッド入力で、実際の描画入力処理を通じて線の点数が増えることを確認。
- 重複画像・カードの個数、300×300の論理キャンバス、下部ヘルプの非表示を確認。
- 分割撮影時は、撮影専用UIカメラの適用後にレイアウトを確定させて取得。実ゲームのカメラ方式にはこの撮影処理を追加していない。
- 初期の画像に見つかった、重複カード、描画オーバーレイによる配置の上書き、OPTIONの名前ラベルの座標違いを修正して再撮影した。

OPTION全31言語・ルーム作成/参加の主要6言語も追加確認した。64項目、43枚、issuesは0、文字欠けの検出0件。結果は `sketchbook-other-languages/review.json` と同フォルダーの `text-audit.txt` に保存。各実行ログのC#コンパイルエラーと例外も0件。

## 未確認・残る作業

- Steam/EOS実接続のマルチ動作は今回未検証。ロビー画像はオフラインの表示確認で、接続済み4人の動作を確認した画像ではない。
- コントローラーはInput Systemの合成デバイスで確認。実機の手動操作は未実施。
- GPU負荷・実機フレーム時間の計測は未実施。追加は主に少量のUI画像で、通常レイアウトは変更時に更新する。
- 翻訳文そのもののネイティブ校閲は実施していない。既存翻訳を使用した文字収まりの確認。
- マルチ・OPTIONも含めて試験用の外観。ユーザーによるデザイン確認後に配布版への適用を判断する。

## 適用範囲と復元

`Settings.asset` の `enableInPlayerBuilds` は **0**。通常の配布版には未適用で、Steamへのアップロードは行っていない。

元の表示へ戻す場合は `stageSelect`、`characterDrawing`、`otherScreens` の該当フラグをOFFにし、Play Modeを開始し直す。`otherScreens` だけOFFにすればマルチ・OPTIONの試験表示を個別に無効化できる。

今回の作業ではコミット・プッシュは行っていない。作業前から存在する他の変更は保持している。
