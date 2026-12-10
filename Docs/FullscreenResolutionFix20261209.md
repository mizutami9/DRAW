# フルスクリーン解像度の切り替え停止（2026-12-09）

## 原因と修正

`DisplaySettings.GetResolutionChoices`は、候補一覧の上限を`Screen.currentResolution`から毎回生成していた。このWindows環境のFullScreenWindowでは、その値が選択中の描画解像度になる。1920×1080から1280×720へ変更すると候補が1280×720のみになり、次の切り替えが同じ値の再選択になった。

候補一覧と保存設定の上限は、ウィンドウが置かれているモニターの`Screen.mainWindowDisplayInfo`から取得する。初期化中に情報が取れない場合は`Display.main.systemWidth/systemHeight`、最後に既定値を使う。描画解像度を上限にする経路は残さない。フルスクリーンの方式・既存の解像度候補・設定保存キーは維持。

API参照：[Unity 6.1 Screen.mainWindowDisplayInfo](https://docs.unity3d.com/6000.1/Documentation/ScriptReference/Screen-mainWindowDisplayInfo.html)。

## 実機確認

EditorのGame Viewでは実際のSetResolutionを確認できないため、製品と同じUnity 6000.1.2f1・D3D11・resizableWindow=falseで、小さなWindows再現用EXEを作成した。ゲームで使うDisplaySettings.csをそのまま組み込み、保存先はNicoDrawDisplayQAに分離した。ユーザーの元のUnityは終了していない。

- 修正前：フルスクリーンで8回変更し、5回が同じ解像度の再選択。1280×720へ変更すると候補も1280×720のみになることを記録。
- 修正後：1280×720 → 1600×900 → 1920×1080の8回連続変更で停止0回。選択値と実際のScreen.width/heightが全て一致。
- ウィンドウ表示で4回変更、フルスクリーンへの復帰も一致。
- 1280×720フルスクリーンを保存し、EXEを終了・再起動して同じ設定と全候補が復元されることを確認。
- 隔離した製品プロジェクトでもコンパイルエラーなし。

記録：`.tmp/display-resolution-20261209/baseline/`、`fixed-final/`、`restored/`。実機環境は1920×1080のモニター。別モニター・別GPUでの確認は未実施。

## 再実行

`Tools/DisplayResolutionReview/Run.ps1`で、通常のゲームシーンやSteamを起動せずに画面設定処理を検査できる。テスト中は一時的に画面モードを切り替える。確認用コードはTools配下に置き、通常のゲームビルドへ含めない。

今回の修正はプロジェクトへ反映済み。配布済みのSteam Build 27246241には未反映。
