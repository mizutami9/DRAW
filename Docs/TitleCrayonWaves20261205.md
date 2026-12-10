# タイトルの筆跡・群れ演出の再調整

2026年12月5日。今回も通常ステージへ展開しない。

## 変更内容

- 塗り素材を新しい `crayon-strokes-v2.png` に変更。灰色のクレヨンによる長い不規則なストロークと、紙を残した隙間を持つ素材。前の均一な粒子中心の素材は削除せず保管。
- Shaderの均等な2層平均をやめ、主となる筆跡の方向を残して、補助ストロークを少量だけ重ねる。白い紙の部分を緑で埋めていた最低濃度も除去。粒子感パラメータは0.7→0.15へ下げ、ノイズ追加に頼らない。
- 輪郭の基準幅を0.045→0.07875（1.75倍）へ変更。少しずらした3本の線を重ね、素材の筆圧により輪郭を変える。緑の彩度を上げる。
- 紙飛行機12〜22、蝶12〜18、風船10〜16、気球8〜12、羽16〜24の群れをランダムに表示。飛行機は時間差で飛来、蝶は揺れながら横移動、風船・気球は上昇、羽は回りながら落下する。
- 48個を事前生成して再利用し、8〜14秒間隔で群れを出す。直前と同じ種類を避ける。入力を遮らず、メニュー・ロゴより後ろに描画する。

## 確認先

[比較画像と5種類の群れ](../Artifacts/TitleCrayonWaves20261205/index.html)。前回のフェルト状に見えた画像を `before-title.png` / `before-closeup.png` として残してある。

検証JSONとログの最新結果を優先する。チェックでは数だけ生成して画面外に消えていないことを確かめるため、各群れについて実際に画面内・一定以上の透明度で8個以上見えることも調べる。

最終結果: `Artifacts/TitleCrayonWaves20261205/final/review.json`。29項目合格、19枚撮影、検出問題0。最終撮影での画面内・透明度条件を満たす数は紙飛行機15、蝶10、風船11、気球8、羽18。これは矩形位置と透明度の検査で、メニューの裏に隠れる部分までピクセル単位で計測した数ではない。実画像でも群れを確認した。床の長短・厚み違い、指定5解像度、Colliderのサイズ維持、通常ステージ1-1に実験描画が残らないことも確認した。

長い床で同じ白抜けが反復する初回画像を確認したあと、参照座標を低周波で連続的に変え、筆跡自体は平均化せずに反復を抑えた。最終ログにC#・Shaderのコンパイルエラーや例外はない。ログは `.tmp/title-renewal-20261205/waves-final.log`。

## 使用素材・実装

- 新素材: `Assets/Resources/UI/TitleRenewal/crayon-strokes-v2.png`（不透明な筆跡マスク、sRGB無効、Repeat）。
- 既存の透過輪郭線PNGと5種類の演出PNGを再利用。
- 更新: `TitleCrayonSurface.shader`、`CrayonSurface.asset`、`TitleCrayonSurfaceProfile.cs`、`TitleSketchbookAmbient.cs`、Editor限定の `TitleRenewalReviewExporter.cs`。
- 適用入口は引き続き `StageLoader.ShowTitlePlayground` の3個の床のみ。床の位置・寸法・Collider・物理・通常ステージ・共通Material・Prefabは今回変更していない。
- 新素材は既存の塗り1枚との入れ替えであり、同時に使う床のテクスチャは2枚のまま。群れは最大48個のプール。GPU時間の厳密な比較は今回未実施。

## 素材生成記録

imagegenスキルの組み込みimage_genを使用。元の生成画像は保持し、プロジェクトへコピーした。画像の引き伸ばしや後処理で筆跡を捏造していない。新規生成は塗り1点だけ。

```text
Use case: stylized-concept. Production repeatable 2D material texture, a close straight-on scan of ACTUAL HUMAN CRAYON STROKES on ivory paper. Square texture, grayscale wax crayon coverage mask: ivory-white paper, dark charcoal-gray crayon marks (NOT pencil), no colors, no border or object silhouette. Critical: make the actual hand movements clearly readable: around 12 to 20 BROAD, LONG irregular back-and-forth crayon strokes, predominantly sweeping gently diagonally from lower left to upper right. Each stroke has its own blunt rounded tip, tapered pressure release, heavier wax ridge on one side, uneven width and visible drag direction, sometimes retraced with darker firm pressure. Several overlapping dense dark areas, other much lighter brushed areas, and 20 to 30 percent entirely untouched white paper in irregular long slivers and gaps BETWEEN strokes. Make long directional stroke shapes the dominant visual feature, NOT uniform tiny grain. Different strokes begin and end at different places, slight changes of angle and curved hand gesture, no regular parallel ruled stripes. Wax paper tooth only secondary fine detail. No felt, sponge, fabric, stippling, sand, clouds, grass, evenly distributed noise, uniform texture filter, 3D, shadows, text, scene or platform. Consistent coverage near all four edges for tiling; some strokes continue past edges. Real tactile crayon wax scan, attractive purposeful sketchbook marks.
```

Steamへの反映やコミット・プッシュは今回行っていない。
