# 1-1 クレヨン床の試験適用

タイトルで調整した筆跡・輪郭を、1-1の矩形Platform 15個へ適用した。他の通常ステージ、Wallなどの別種の地形、ステージJSONには適用・変更していない。

- 適用入口: `Assets/Scripts/StageLoader.cs` の生成直後。`data.id == "1-1"` とPlatform、矩形であることを明示的に確認する。
- 使用素材・パラメータ: タイトルと同じ `TitleCrayonSurface` / `CrayonSurface.asset`。素材の再生成なし。
- 位置、サイズ、回転、Collider、物理、リンク、ID、ステージ構成は維持。見た目のRendererのみ変更。
- `TitleCrayonSurface` のクラス名は今回改名せず、試験範囲を明示したコメントへ更新。

## 実画面と検証

[5枚の画像・検証一覧](../Artifacts/Stage1Crayon20261205/index.html)

- [開始地点・変更前](../Artifacts/Stage1Crayon20261205/ja-1-1-start-before-1920x1080.png)
- [開始地点・変更後](../Artifacts/Stage1Crayon20261205/ja-1-1-start-after-1920x1080.png)
- [全景](../Artifacts/Stage1Crayon20261205/ja-1-1-overview-1920x1080.png)
- 上部と右側の拡大も同フォルダーに保存。

Unity 6000.1.2f1の実シーンで4項目に合格、5枚撮影、検出問題0。15個への適用、描画切替前後のTransform・Collider寸法・offset・trigger状態の一致、既存Colliderの維持、1-2で実験描画が0個になることを確認した。C#／Shaderコンパイルエラー・例外なし。クリア試験や実機マルチの再検証は今回行っていない。

全景・上部・右側の画像は確認用にカメラ位置を変えて撮影したもの。製品の追従カメラ設定は変更していない。

ログ: `.tmp/title-renewal-20261205/stage1-crayon.log`。

1-1だけ元へ戻す場合は、StageLoaderの明示的な1-1条件ブロックを外す。タイトルの試作と素材は残せる。Steamへのアップロード、コミット・プッシュは今回実施していない。
