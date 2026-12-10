# 1-1 明るい草原の配色3案

[前回・A・B・Cの実画面比較](../Artifacts/Stage1Meadow20261205/index.html)

## 色

| 案 | 内部の基本色 | 輪郭色 | 内部色のHSV（概数） |
| --- | --- | --- | --- |
| A：明るい黄緑 | #B9DB87 | #579C3C | H84° / S38% / V86% |
| B：鮮やかな若草色 | #A9D969 | #4E9633 | H86° / S52% / V85% |
| C：柔らかい黄緑 | #C9E3A0 | #649E46 | H83° / S30% / V89% |

3案は同じ筆跡、粒子、塗り密度、明暗差、輪郭幅・形状を使い、配色のみを変更した。1-1は指定候補色を使うAを仮設定にしている。

開始地点画像の床内部（x180〜899、y780〜894）のRGB中央値も確認し、Aは#B9DA87、Bは#A9D869、Cは#C8E2A0だった。細かな筆跡の明暗はあるが、実画面の中心色も指定した黄緑系になっている。

## 青緑への濁りの対策

前の薄い塗りは、透明な描画に背景の青緑が混ざっていた。今回は1-1専用Profileの `Opaque Pigment` を有効にし、内部に独立した色を持たせる。透明度を下げて淡くする方式ではない。3案とも内部の基本coverageは同一である。

内部の色相・彩度・明度をProfileの色で直接設定し、元のクレヨン画像の筆跡と紙の目を、色の細かな明暗差として重ねる。大きく白い部分へ抜ける高コントラストは復活させない。輪郭は既存の実クレヨン線の描き重ねを維持し、色だけをそれぞれの草原色に合わせた。

## 実画面での評価

- Aは背景の薄い山・木、草花に馴染み、木箱の茶色、鍵の黄、キャラの赤が分離して見える。今回の基準に推奨。
- Bは草原らしい若々しい緑の印象が最も強く、草花との色のまとまりがよい。Aより地形自体の存在感がある。
- Cは明度が高く穏やかで、キャラやギミックを邪魔しにくい。Aより柔らかい印象を優先したい場合の選択肢。

評価は実画面の目視による。ユーザーテストによる定量評価ではない。

## ファイル

- `Assets/Resources/UI/TitleRenewal/Stage11MeadowA.asset`
- `Assets/Resources/UI/TitleRenewal/Stage11MeadowB.asset`
- `Assets/Resources/UI/TitleRenewal/Stage11MeadowC.asset`
- 専用Shader、`TitleCrayonSurfaceProfile.cs`、`TitleCrayonSurface.cs`: 既存の表示には無効となる `opaquePigment` オプションを追加。
- `StageLoader.cs`: 1-1の床15個と外周枠3面にAを仮適用。
- `TitleRenewalReviewExporter.cs`: 配色3案と前回B案を同じ場所で比較するモードを追加。

新しい画像生成はなし。タイトル用Profile、背景・キャラ・草花・ギミックの素材、1-1のステージJSON、共通StageObjectFactoryは変更していない。

## 検証

Unity 6000.1.2f1で実シーンを起動。前回B案と新3案について、開始地点・全景・上部・右側・外周枠の5箇所、計20枚を1920×1080で撮影し目視確認した。

8項目合格・検出問題0。18面への適用、Profileの読込、筆跡・輪郭幅の維持、3案のcoverage・濃さ・明暗差の一致、Transform・Colliderのサイズとoffsetの維持、1-2への非適用を検査済み。最終ログにC#／Shaderコンパイルエラーや例外なし。

ログ: `.tmp/title-renewal-20261205/stage1-meadow-review1.log`。確認資料は `Artifacts/Stage1Meadow20261205/final/review.json`。変更していないステージJSON・タイトル用Profile・共通FactoryのSHA-256は比較フォルダーの `baseline-hashes.json` と照合した。

ほかのステージへの展開、Steamアップロード、コミット・プッシュは今回行っていない。クリア試験・実機オンラインの再検証も今回の範囲外。
