# 10-1の氷・11-3の移動床（2026-12-05）

[変更前後の確認ページ](../Artifacts/IceMovingArt20261205/index.html)／[検証結果](../Artifacts/IceMovingArt20261205/review.json)。全45ステージの一覧も該当画像を更新する。

## 実装

- 10-1のIceFloor全192個に、専用のIce Profileを適用。塗り#B6E5F1、輪郭#4D9EC2。雪の通常地形と見分けられる水色にし、塗りの明暗差を抑えた。
- 11-3のMovingPlatformに専用Profileを適用。塗り#ACD7E8、輪郭#4F91AF。遊園地の配色に合う青系とした。
- 既存のクレヨン筆跡・輪郭テクスチャを再利用。画像生成は行っていない。
- 移動床の描画はオブジェクト座標でサンプリングし、筆跡も床と一緒に移動する。
- Rigidbodyを持つ移動床は、静的な床と内部輪郭を結合しない。
- 静的地形でも異なるProfile同士の輪郭を消さない。氷と雪、水槽の砂と岩など、異なる材質の境界を維持する。

氷のStageIceSurface・ゼロ摩擦Material、移動床のRigidbody、Collider、補間設定、移動コントローラー、オブジェクトIDはそのまま。別ステージの氷・移動床には無条件に展開していない。

## 検証

Unity 6000.1.2f1の隔離プロジェクトで35項目に合格。コンパイルエラー・例外0件。

- 氷192個のProfile、元のCollider参照、StageIceSurface、摩擦0・反発0の共有Materialを確認。
- 氷の描画切替前後でCollider形状・位置・回転・拡縮が一致。
- 摩擦1の検証用物体を実際に氷へ接地させ、横速度3を与えて1秒進めた後も2.8以上を保持することを確認。
- 移動床のKinematic・Interpolate設定、輪郭非結合、Shaderのオブジェクト座標設定を確認。
- 既存コントローラーによる横移動1秒で約1.75、縦移動0.5秒で約0.6移動することを確認。床の描画位置が本体に追従する。
- 6-1、10-1、11-3のテーマ・表示層・物理構造も確認し、全体図とプレイ倍率画像を取得。

縦移動は検証用に後半の位置を用意してから既存処理を進めた。画像は検証用の停止・キャラ配置を行い、11-3は撮影中だけ暗闇を外している。ゲームの明るさ・カメラ・スポーン処理は変更していない。

通しクリア、Steam/EOSの実回線試験、GPU負荷の比較測定は実施していない。

## 変更ファイル

- `Assets/Scripts/StageArtRollout.cs`：対象2ステージの特殊地形とProfileを追加。
- `Assets/Scripts/TitleCrayonSurface.cs`：IceFloor・SlipperySlope・MovingPlatformの描画を許可。座標設定の検証用getter。
- `Assets/Scripts/Stage11ArtDirector.cs`：異なる材質との境界維持、動く床の筆跡を本体へ固定。
- `Assets/Resources/UI/StageArt/Ice.asset`、`MovingPlatform.asset`とmeta。
- `Assets/Editor/SpecialTerrainArtReview.cs`、`StageArtRolloutReview.cs`、`TitleRenewalReviewExporter.cs`：検証・撮影。

StageData、ステージJSON、StageIceSpeedrunController、StageMovingGauntletController、StageGimmickSyncManagerの変更はない。

Scene・Prefab・共通Materialを直接変更していない。既存の表示切替とStageArtRolloutの対象条件で元へ戻せる。Steamアップロード、コミット・プッシュは行っていない。
