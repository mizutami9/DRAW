# 1-1 内部の塗り3案と外周枠

[現行・A・B・Cを同じ場所で比較](../Artifacts/Stage1CrayonVariants20261205/index.html)

## 実装

1-1専用のProfileを3点追加し、内部の色・濃さ・明暗差と筆跡の大きさを調整した。全案で既存のクレヨン素材と濃い輪郭を維持し、新しい画像生成は行っていない。

| 設定 | 現行 | A | B | C |
| --- | --- | --- | --- | --- |
| 内部色 RGB | .18/.73/.11 | .30/.64/.25 | .40/.64/.34 | .46/.65/.40 |
| Fill Density | .90 | .70 | .46 | .26 |
| Fill Contrast | 1.00 | .60 | .46 | .40 |
| Stroke Size | 3.80 | 1.65 | 1.65 | 1.65 |

輪郭色、輪郭幅、輪郭素材、輪郭筆跡長は同一。`Fill Contrast` は内部だけを調整し、元の筆跡の細かな粒子は調整前のマスクから保持する。大きい白抜けは小さい筆跡として分散し、緑と紙の明暗差も抑えた。

今回は面積により自動的に設定を変える方式を採らず、ステージ内を同じProfileで統一した。細い足場と大きい面の間で唐突な質感変更を起こさず、Inspectorで調整できる。Bを1-1の仮設定とした。承認済みの最終決定という意味ではない。

外周の枠はStageBoundaryの既存BoxCollider2D 3個（天井・左壁・右壁）の寸法を参照し、Rendererだけを置き換えた。旧表現の継ぎ目用の紙・鉛筆表示は隠す。Colliderや枠の位置・大きさは変えていない。

## 調整場所

- `Assets/Resources/UI/TitleRenewal/Stage11CrayonA.asset`
- `Assets/Resources/UI/TitleRenewal/Stage11CrayonB.asset`
- `Assets/Resources/UI/TitleRenewal/Stage11CrayonC.asset`

タイトルは既存の `CrayonSurface.asset` を使い続ける。そのassetの内容は今回変更していない。追加した `fillContrast` の初期値は1なので、既存の塗りの計算を維持する。

変更コード: `TitleCrayonSurfaceProfile.cs`、`TitleCrayonSurface.cs`、専用Shader、`StageLoader.cs`、Editor限定の `TitleRenewalReviewExporter.cs`。通常ステージへの適用条件は引き続き `data.id == "1-1"` のみ。

## 実画面の評価

- Aはクレヨンらしさが明確で、現行よりキャラクターとギミックを分離しやすい。大きい床の筆跡はまだやや目立つ。
- Bは赤いキャラクター、木箱、スイッチ、鍵などの色と形を追いやすく、床の筆跡と輪郭も読める。今回の仮設定に推奨。
- Cは視界の妨げが最も小さい一方、床と背景の区別を濃い輪郭に依存する。薄い色が好みの場合の選択肢。

これは取得した実画面に対する目視評価であり、プレイヤーを対象とした視認性の計測ではない。

## 検証結果

Unity 6000.1.2f1で実起動し、現行・A・B・Cそれぞれ開始地点・全景・上部・右側・枠の5箇所、計20枚を1920×1080で撮影。

7項目合格・検出問題0。15個のPlatformと3個の枠への適用、全Profileの読込、輪郭設定の一致、地形18個のTransform・Colliderサイズ・offsetの維持、Colliderの存続、1-2へ追加適用されないことを確認した。最終ログにC#／Shaderコンパイルエラー・例外なし。

初回は検証コードが非表示の足場の親メタデータを取得できず停止したため、非表示オブジェクトも参照するよう修正して再撮影した。ゲーム本体の生成処理の例外ではない。

ログ: `.tmp/title-renewal-20261205/stage1-variants-final.log`。

`1-1.json`、共通のStageObjectFactory、タイトル用Profileは変更していない。比較フォルダーの `baseline-hashes.json` に作業前のSHA-256を保存。クリア試験・実機マルチの再検証、Steamアップロード、コミット・プッシュは今回未実施。
