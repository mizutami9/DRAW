# 追加キャラ・部位選択・カメラ試験（2026-12-06）

## 追加キャラ

以前の追加処理は、生成済みの体を複製・再構築した一方、能力コンポーネントはAwakeの初期値のままだった。見た目・能力・確定インクの不一致が生じ、全体インク計算も実際の描画と合わなくなっていた。

追加キャラは、同じ種族の初期描画から生成する。種族ユニークのステージでは、従来と同じ規則で未使用の許可種族を選ぶ。全種族の描画と反転状態を初期化し、体と能力を同じデータから構築する。元キャラの描画・能力、ユーザーの保存済みプリセット、Qでの構築済み体の再利用は維持する。

`DrawManager.CreateDefaultState` は作業中データやオートセーブを変更せず初期データを作り、`GetStateInk` がその種族の有効部位だけを計算する。`StageManager.AddLocalCharacter` で追加後の全体上限を事前に確認し、超える場合は既存のローカライズ済み通知を出して追加を取り消す。拒否時に描画データを確定保存しない。

## 部位選択

ボタン名から選択を判断していたため、部位のenumとボタン名が一致しないボタンや、ステージ内の共通スタイルで黄色が失われていた。`PartButtonCommand.Part` と、その画面に紐付く `DrawManager.CurrentPart` を比較し、選択中だけ黄色にする。ペン・消しゴム・太さの選択は従来どおり独立している。

## カメラ

ユーザーの「おすすめの方式で試す」という承認に基づく試験変更。

- 全員の範囲をもとに、中間位置と必要な倍率を求める。
- ステージごとの範囲と、最大半高12の読みやすさ上限を維持する。
- 上限を超えたときの、自機中心への切り替え・倍率縮小を廃止する。
- 全員を収める位置補正は、補間後のカメラを即座に動かすのではなく、補間する目標へ適用する。再集合の境目の跳びもこれで除去する。
- 操作・観戦対象が画面外へ出ない範囲で、グループ方向の景色を残す。
- 固定カメラ、準備部屋のアンカー、分割画面それぞれの既存制御は維持する。

参考にしたのは、GDC 2015の分析で紹介されるスマブラの、最小・最大範囲内のズーム、平均位置、補間という組み合わせ。Spelunkyは同資料で選択プレイヤー中心の方式とされており、今回のように全体から自機中心へ切り替える必要はない。UnityのGroup Framingも倍率範囲とDampingを個別に扱う。

- [Itay Keren / GDC 2015「Scroll Back」p.67–69](https://media.gdcvault.com/gdc2015/presentations/Keren_Itay_ScrollBack.pdf)
- [Unity Cinemachine 3.1 Group Framing](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/CinemachineGroupFraming.html)

資料は挙動の分析・一般的な構成方法であり、他ゲームのソースコードや内部数値の公開ではない。上記12などの値はNICO DRAWの調整値。

## 検証

- 通常DRAWは全5種族、ステージ内、2人分割で選択部位の黄色表示を確認。
- 750 INKの人から追加し、新キャラは258.3 INKの初期状態、2人合計1008.4／1200となることを確認。
- 実際の投擲速度計算がそれぞれの腕インクを参照することを確認。
- 追加キャラをステージ内で描き直して「完成」を押した後、腕の能力・投擲力が増え、Q切り替え後も描画と確定インクが維持されることを確認。
- 既存の過剰インク状態からの追加を拒否。14-2の種族ユニーク制約も維持。
- カメラ構図回帰617項目成功。離隔の境目で倍率が縮小しないこと、自機を画面内に保つこと、倍率上限、構図の連続性を含む。
- Unity実行時の検証1152項目成功、問題0件。実画面7枚と、4体の離隔・再集合映像を取得。
- 元のUnityを終了せず、保存先会社名をQA用にした隔離プロジェクトで実施。

今回の4体映像はカメラの位置検証用であり、4人の実通信・攻略テストではない。Steam配布版への再アップロードは行っていない。

Windows確認版は `D:/CodexBuildWorkspace/PICO/steam-product-20261206/Builds/NICO DRAW/NICO DRAW.exe`。製品版と同じ全45ステージのローカル確認用Monoビルドで、会社名を `PICO Title Renewal QA` とし、通常の製品版とは保存先を分けている。Steam配布用のIL2CPP成果物とは別の確認版。

結果：`Artifacts/TitleRenewal20261205/fresh-character-camera-final/index.html` と同ディレクトリの `review.json`。実行ログは `.tmp/title-renewal-20261205/fresh-character-camera-final.log`。

主な変更ファイル：`DrawManager.cs`、`StageManager.cs`、`SketchbookUiPilot.cs`、`SketchbookUiPilot.Drawing.cs`、`CameraFollow2D.cs`。検証は `FreshCharacterRegressionReview.cs` と `CameraFramingRegression.cs`。地形・パズル・保存形式・通信形式は変更していない。
