# UI操作の不具合修正

## 修正内容と原因

1. ステージのページ切替：新しいページの表示と配色を呼び出し内で確定。旧Selectableの色補間を止め、解放済みボタンが後から着色される競合を解消した。
2. 通常のタイトルでESCを押しても、メニュー操作モードへ切り替わらないように変更。ゲームパッドのSTARTとキーボードのENTERによるメニューアクセスは維持。
3. OPTIONのBGM・SE：紙素材の適用がハンドルとトラックのraycastTargetまで無効化していた。実際にマウスが届く画像の判定を復元。
4. クリアデータのリセット：全画面の暗幕にButtonが付いており、通常のボタンと同じピンク色の紙素材を適用していた。暗幕を操作ボタンの装飾対象から除外し、透過表示を復元。同型の言語選択ポップアップも修正。
5. マルチのホバー移動：旧MultiMenuButtonHoverが移動前の座標を基準に戻していた。新UIでは位置を変えない共通のフィードバックへ統一。旧演出を無効にするときも現在の座標・回転・倍率を保持する。
6. DRAWのペン・消しゴム・太さ：選択状態をDrawManagerの実際のモードと線幅から表示。選択中は黄色、非選択は紙色。選択チェックは非表示。ローカル2人では各DrawManagerを参照する。
7. 左右反転は紫、プリセットは青へ変更し、黄色の選択表示と区別。

描画データ、インク計算、キャラクター生成、オンラインメッセージ、保存形式は変更していない。

## 操作検証

`Artifacts/TitleRenewal20261205/ui-interaction-final/review.json`：**265項目、7枚、issues 0**。

- 合成キーボードでESCを3回押し、タイトルの操作状態が変わらないことを確認。
- ページ切替呼び出し直後と続く5フレームで、解放済みボタンの色が一致することを3往復確認。
- EventSystemの実際のRaycastを通じてBGM・SEのスライダーへ到達し、PointerDown・Dragで値が変化することを確認。音量は確認前の値へ復元。
- リセット確認の暗幕が透過して親の設定画面が残り、キャンセルで設定へ戻ることを確認。クリア記録の実リセットは実行していない。
- 言語ポップアップも透過のまま表示されることを確認。
- ステージ選択、OPTION、言語ポップアップ、リセット確認、マルチ入口、ROOM、作成、参加、ロビー、DRAWの各ボタンでPointerEnter/Exit・Select/Deselectを送り、位置が変わらないことを確認。
- ペン・消しゴムはonClickだけでは動作しない独自のDrawButtonCommandを使うため、実際のPointerClick処理まで通して検証。消しゴム・ペン・太さ10の選択色とチェック非表示を確認。
- 2人分割で、1人目のペンと2人目の消しゴムを別々に黄色表示できることを確認。

コンパイルエラー・検証時の例外は0。作業中のUnityを停止せず、QA用保存領域を使う隔離プロジェクトで検証した。Steam/EOS実接続と実機コントローラー操作は今回未実施。

## Windows確認版

既存の通常Windowsビルド手順で再ビルド。更新先は従来と同じ：

`Builds/NICO DRAW UI 20261206/NICO DRAW.exe`

旧版は `Builds/NICO DRAW UI 20261206 before interaction fixes` へ退避。
コピー途中に容量不足が発生したため、自分で作成した不完全なコピーのみを除去し、完成済みビルドを同一ドライブ内で移動して復旧した。
復旧した確認版を15秒間ヘッドレス起動し、例外・Missing Script・Shaderエラー0件を確認した。追加で隔離プロジェクトの再生成可能なBeeビルドキャッシュのみを削除し、空き容量を約2.82GiB確保。元のプロジェクトのLibrary、素材、セーブデータ、旧版のバックアップは保持した。

今回もプロジェクトの通常起動・ビルドで新UIが有効。Steamへのアップロードは行っていない。

## 主な変更ファイル

- `Assets/Scripts/SketchbookUiPilot.cs`
- `Assets/Scripts/SketchbookUiPilot.OtherScreens.cs`
- `Assets/Scripts/SketchbookUiPilot.Drawing.cs`
- `Assets/Scripts/SketchbookUiPilot.CompactDrawing.cs`
- `Assets/Scripts/DrawManager.cs`（選択状態の読取専用プロパティ）
- `Assets/Scripts/TitleSketchbookController.cs`
- `Assets/Editor/UiInteractionRegressionReview.cs`（検証専用）
