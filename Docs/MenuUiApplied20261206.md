# UI通常適用とメニューのランダム演出

## 反映内容

- ステージ選択右上の「クリアしたステージ」を非表示。クリア数とゲージは維持し、数字の位置を調整。
- ROOM系の旧装飾 `MultiSheetBackground` を非表示にし、ボタンや入力欄の背後に人物・地球等の絵が重ならないように修正。
- タイトルの既存 `TitleSketchbookAmbient` を再利用し、ステージ選択とマルチ各画面でも紙飛行機、蝶、風船、気球、羽の5種類をランダムに表示。
- 同じ演出が連続しない既存の抽選を維持。8〜14秒間隔で複数の絵がまとまって流れる。画面を離れると動いている絵を消す。
- ステージ選択は余白とカードの背後、マルチは右側プレイエリアを使用。全画像のraycastTargetはfalse。ボタンのクリックを妨げない。
- プールは各画面48個まで。演出のたびにGameObjectを作り続けない。通信・物理・進行データには追加しない。
- `Settings.asset` の `enableInPlayerBuilds` を1へ変更。これまでの新UIをEditor限定から通常のゲーム起動・ビルドへ適用。

## 確認

[画像一覧](../Artifacts/TitleRenewal20261205/menu-ambient-release/index.html)

- 隔離Unityで47項目・17枚、issues 0。
- 2画面×5種類の演出で、複数表示、時間経過での移動、非クリック判定、48個のプール維持を確認。
- クリア表示の文字が数字だけになっていること、ROOM系の旧背景が非表示であることを確認。
- マルチ画面を閉じると演出がクリアされることを確認。
- 既存のWindows通常ビルド手順でビルド成功。非Developmentビルドでデバッグ用オブジェクト4個を除去したことをビルドログで確認。
- 作成した確認版を15秒間ヘッドレス起動。プロセスが継続し、起動ログに例外・Missing Script・Shaderエラーがないことを確認。実行時の画面操作とSteam/EOS実接続は今回未実施。

作成したWindows確認版：`Builds/NICO DRAW UI 20261206/NICO DRAW.exe`

これはローカル確認用Windows版。Steam製品版のアップロードは今回行っていない。

## 変更ファイル

- `Assets/Scripts/SketchbookUiPilot.StageSelect.cs`
- `Assets/Scripts/SketchbookUiPilot.Multi.cs`
- `Assets/Scripts/SketchbookUiPilot.cs`
- `Assets/Scripts/TitleSketchbookAmbient.cs`
- `Assets/Resources/UI/SketchbookPilot/Settings.asset`
- `Assets/Editor/MenuAmbientReleaseReview.cs`（検証専用）
- `Tools/CreateMenuAmbientGallery.py`

通常適用を取り消す場合は `enableInPlayerBuilds` を0へ戻す。旧UIへ戻す場合は該当する画面フラグをOFFにしてPlay Modeを開始し直す。既存のビルドを上書きせず、確認版は日付付きの別フォルダーへ保存した。
