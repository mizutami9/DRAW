# タイトル床：輪郭と反復の調整

## 比較画像

[前回との比較・長短・厚み違い・タイトル全体](../Artifacts/TitleCrayonEdges20261205/index.html)

- [前回の拡大](../Artifacts/TitleCrayonEdges20261205/before-closeup.png)
- [今回の拡大](../Artifacts/TitleCrayonEdges20261205/final/ja-floor-thickness-2-1920x1080.png)
- [タイトル全体](../Artifacts/TitleCrayonEdges20261205/final/ja-floor-variant-2-1920x1080.png)

## 輪郭

従来も画像素材はあったが、Shaderでその中央を均一な帯に切り、矩形の距離から4辺を一括生成していた。その制限を取り除いた。

新規の輪郭専用素材 `crayon-outline-dry-v3.png` は、筆圧・太さ・濃淡・かすれが異なる乾いたクレヨン線の透過画像。元の塗り素材・基本色・塗り密度は維持した。

- 透過画像の実際の輪郭を使用し、均一な帯への切り揃えをやめる。
- 上下左右を独立した筆跡として描き、角は筆跡の重なりと短いはみ出しで表現する。完全な矩形の留め継ぎは使わない。
- 2本目の線は全周同じ濃度で重ねず、筆圧に応じて部分的に重ねる。
- テクスチャ由来の幅・濃淡変化に加え、長手方向の筆圧倍率を滑らかに変える。単純な正弦波を輪郭線として描く方式ではない。
- 輪郭と塗りは同じ色系統の透過ピグメントとして合成する。数学的な硬い内周境界ではなく、素材のかすれを残して馴染ませる。

## 内部の反復

承認済みの `crayon-strokes-v2.png` をそのまま使用。新たな粒子・ノイズを重ねていない。

従来の単純Repeat＋周期的な座標変化をやめ、座標領域ごとに異なる参照位置・小さな角度・倍率で同じ筆跡をサンプリングする。隣接する4候補を狭い領域で切り替える。ほとんどの部分では1候補が支配的になる重み付けにし、等分平均による筆跡のぼけを避けた。切替境界では連続する重みを使う。

白抜けの位置が同じ間隔で繰り返すことを抑えながら、元の方向性・濃淡・紙の塗り残しを維持する。

## 変更ファイルと範囲

- `Assets/Resources/UI/TitleRenewal/TitleCrayonSurface.shader`
- `Assets/Resources/UI/TitleRenewal/CrayonSurface.asset`
- `Assets/Resources/UI/TitleRenewal/crayon-outline-dry-v3.png` とmeta
- `Assets/Scripts/TitleCrayonSurfaceProfile.cs`: 輪郭の筆跡長 `Outline Stroke Length` を追加。
- `Assets/Scripts/TitleCrayonSurface.cs`: 上記パラメータを専用Materialへ渡す。
- `Assets/Editor/TitleRenewalReviewExporter.cs`: 床のみを再確認するオプションを追加。既存の群れ演出用チェックは維持。

通常ステージへ適用していない。今回の作業前後で `StageLoader.cs`、`StageObjectFactory.cs`、`StageData.cs` のSHA-256が変わらないことも確認済み。保存先は比較フォルダーの `unchanged-physics-inputs.json`。床の位置・寸法・Collider・物理・ステージ構成は変更していない。

## 検証

隔離Unity 6000.1.2f1で実画面を起動。長短・厚み違いとタイトル全体を撮影して確認済み。床サンプルは幅2／6／11、厚み0.25／0.8／1.5。タイトルの3床は従来の寸法のまま。

最終結果は14項目合格・14枚撮影・検出問題0。`Artifacts/TitleCrayonEdges20261205/final/review.json`、ログは `.tmp/title-renewal-20261205/edges-final.log`。指定5解像度とCollider維持、通常ステージ1-1への実験描画の持ち越しがないことを検査済み。最終ログにC#／Shaderコンパイルエラーや例外なし。

初回の共通検証は、今回変更していないランダムな羽の群れが撮影した瞬間に画面内4個となり、既存の「8個以上」の確認で停止した。床専用モードで撮り直し、演出の合格結果には算入しない。今回の演出コードは変更していない。

床は引き続き3個のMeshRenderer。画像参照と合成の計算量は増えているため、Renderer数が同じことだけを理由にGPU負荷が同じとは断定しない。実機GPU時間の厳密な比較は未実施。

## 新規素材の生成記録

imagegenスキルの組み込みimage_genを使用。新規生成は輪郭1点。元画像の透明度を保持してプロジェクトへコピーし、UVの参照範囲で余白を除去した。旧素材も残している。

```text
Use case: stylized-concept. One production 2D GAME TEXTURE: a single long horizontal DRY WAX CRAYON OUTLINE stroke, charcoal gray on true transparent background. This is a scan of a real crayon mark, not a platform, frame or geometric line. Use a wide horizontal canvas. The stroke occupies the middle band with generous transparent margin above and below. Overall straight horizontal hand gesture but clearly handmade: the width varies noticeably from thin broken wax scrapes to thick pressed areas, repeated overlapping passes merge only in some places, a few dry gaps split the stroke, irregular chunky soft edges, long streaks of transparent paper tooth through its interior, lighter drag at released pressure, blunt irregular ends. About 30 percent variation in thickness and opacity along its length. The center line should stay fairly steady: do NOT make a sine wave or a perfectly smooth vector wavy line. A confident artist scribbled two or three crayon passes along the same edge, with one pass starting halfway and another ending early. Authentic directional wax drag and little clumps, NOT uniform sponge/felt/noise. Fine grain is secondary. Charcoal GRAY wax only; no color. No words, shadow, border, rectangle, extra doodle or object. One continuous long crayon mark only; fully transparent background.
```

通常ステージへの展開、Steamアップロード、コミット・プッシュは今回実施していない。
