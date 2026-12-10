# UI・追加キャラクター・ロビー復帰の修正（2026-12-06）

## 変更内容

- ステージ選択のページ送りとページ数を30基準ピクセル上げた。
- 参加案内はタイトルとステージ選択だけに表示。ステージ選択の左上をタイトル同様の、枠・LOCAL見出しのないアイコン＋参加案内に変更。
- タイトルの `DRAW TOGETHER. PLAY TOGETHER.` を非表示。
- クリア画面の次へ・ステージ選択ボタンに、共通の紙素材、役割色、選択・ホバー表現を適用。既存のコールバック、ホスト権限、クリア演出は維持。
- OPTION音量つまみを30×34の紙素材へ変更し、以前の点・装飾線を非表示。ドラッグ用のRaycastは維持。

## 不具合の原因と修正

### 追加キャラクターの手足が動かない

`Instantiate` は生成済みの線オブジェクトを複製するが、`BodyBuilder.generatedSegments` などの実行時レジストリは複製しない。Q切り替えの再構築省略によって、線はあるのにアニメーション対象が登録されていなかった。

`StageManager.AddLocalCharacter` で、追加時に一度 `BuildFromDrawing` を呼ぶ。種族ユニーク制約のあるステージは既存の `AssignSpeciesToPlayer` による構築を利用する。Q切り替えの軽量化は維持。

### ロビー→ステージ選択→戻ると足場が消える

`OpenStageSelect` は `HideStages` でタイトル足場を破棄していたが、ロビーへ戻る2経路には再構築がなかった。

ホストの `BackFromStageSelect` と参加側の `CloseStageSelectWaitingForHost` に、共通の `RestoreLobbyPlayground` を追加。タイトル足場・カメラ・ローカルプレイヤーの物理状態と位置を復元し、オンラインの部屋自体は作り直さない。

## 確認

実行テストはユーザーのUnityを閉じず、`.tmp/release-candidate-unity` の隔離プロジェクトで実施。会社名をテスト用に切り替え、通常の保存データを保護する。

検証コード：`Assets/Editor/UiFollowupRegressionReview.cs`。既存の `UiInteractionRegressionReview` も同時実行する。

- 1920×1080、2560×1440、1280×720、1920×1200、2560×1080でページ送りの画面内配置。
- SINGLEの追加→Q→移動時の手足の回転変化。Qを繰り返しても線のインスタンスが再生成されないこと。
- ロビー復帰2経路でタイトルデータ、床コライダー、プレイヤーが床より下へ落下し続けないこと。
- スライダーを実際のPointerDown・Dragで操作。マウス・フォーカスの既存回帰確認。
- クリアボタンの共通素材・操作演出、参加案内の表示範囲。

ロビー復帰のテストはローカルでの状態遷移確認であり、Steam/EOS実回線での2台接続テストは今回実施していない。

結果：300項目成功、問題0件、実画面18枚。コンパイルエラー0件。

結果と実画面：`Artifacts/TitleRenewal20261205/ui-followup-final/review.json`、同ディレクトリの `index.html`。

Windows確認版も `Builds/NICO DRAW UI 20261206/NICO DRAW.exe` に更新。通常のWindowsビルド成功後、15秒の起動継続と例外・スクリプト欠落・Shaderエラー0件を確認した。旧確認版は `Builds/NICO DRAW UI 20261206 before followup fixes` に退避。Steamへのアップロードは行っていない。

## 変更範囲・復元

主な変更は `StageManager.cs`、`UIManager.cs`、`TitleSketchbookController.cs`、`SketchbookUiPilot.cs`、`SketchbookUiPilot.StageSelect.cs`、`SketchbookUiPilot.OtherScreens.cs`。ステージJSON、物理形状、保存形式、通信パケット形式は変更していない。

復元は今回の差分のみを戻す。進行中の他のアート・UI差分があるため、ファイル全体の無条件な `git restore` は行わない。
