# タイトルの床・演出 試験導入

## 確認画像

[比較ギャラリー](../Artifacts/TitleCrayon20261205/index.html)から変更前後・3案・拡大・解像度別画像・5種類の演出を確認できる。

- [変更前の床](../Artifacts/TitleCrayon20261205/final/ja-floor-before-1920x1080.png)
- [変更後・標準](../Artifacts/TitleCrayon20261205/final/ja-floor-variant-2-1920x1080.png)
- [薄め](../Artifacts/TitleCrayon20261205/final/ja-floor-variant-1-1920x1080.png) / [濃いめ](../Artifacts/TitleCrayon20261205/final/ja-floor-variant-3-1920x1080.png)
- [長短・厚み違いの拡大](../Artifacts/TitleCrayon20261205/final/ja-floor-thickness-2-1920x1080.png)

標準を仮採用。品質承認後の通常ステージへの展開は別作業とし、今回適用していない。最初の撮影で太すぎる輪郭と反転反復の模様を発見し、線幅・塗りのサンプリングを調整して撮り直した。

## タイトル全般への対応

- CPUはタイトル用の独立したデモ役。ローカル2人目が参加すると同じ青色のデモ役が消える。オンラインは従来どおり別ロビーへ遷移し、遠隔参加者がCPUと置き換わってこのタイトルに出現する仕組みではない。今回オンライン構造は変更していない。
- F/Xは全31言語で「アクション／ACTION」に変更。猫のひっかきなど種族により異なり、つかむ・投げるも含むためSKILLより広い言葉を採用。
- プレイ案内の `ESC: MENU` と `START: MENU` は削除。ESCは設定を直接開く機能ではなく、キーボード／パッドでメニューボタンを選ぶためのフォーカス切替として維持。操作中の矢印がメニューを誤操作しないために必要。設定ボタンの機能は従来どおり。
- 既存の紙飛行機・蝶・風船・気球・羽PNGを使うランダム通過演出。直前と同じ絵を避け、8〜17秒間隔で出現、最大2つのUIオブジェクトを再利用。タイトル外では非表示。ゲーム当たり判定なし。
- 猫の顔・星・きのこ・花・ひまわりを、左上・左下などの余白へ薄く配置。ロゴやボタンの前には描画しない。

## 床の実装方式

塗りと輪郭の個別画像素材＋専用Shader＋サイズを渡すコンポーネントの組み合わせ。完成した床の絵を横に引き伸ばしていない。

- 塗りは本物のクレヨンに近い粒子・筆圧・塗り残しを持つPNG。ワールド座標相当のローカル座標で繰り返し、別角度・別周期のサンプルを重ねて反復を軽減する。
- 輪郭は独立した透過のクレヨン線PNG。線の実体範囲をUVで参照し、床寸法から輪郭までの距離を求めて、線幅をワールド寸法で維持する。塗り素材の筆圧で微小な輪郭の変化を付け、二度描きの線を重ねる。
- 床ごとに幅・厚みと素材のオフセットを変える。Meshは4頂点・2三角形。Collider、本体Transform、Rigidbody、保存データには触れない。
- 既存Rendererを無効にして、タイトル専用MeshRendererに置き換える。元のRendererは変更前比較用に保持する。通常のStageObjectFactory、共通Material、共通Shader、Prefabは変更しない。
- 適用入口は `StageLoader.ShowTitlePlayground` のPlatformだけ。通常ステージの生成経路から呼ばない。

## 使用画像と変更ファイル

新規生成は次の2点のみ。imagegenスキルの組み込みimage_genを使用。元画像を残してプロジェクトへコピーし、画像加工によるテクスチャの引き伸ばしやベイクはしていない。プロンプトは [素材記録](TitleCrayonAssetPrompts20261205.md) に保存。

- `Assets/Resources/UI/TitleRenewal/crayon-fill-v1.png`: 不透明なクレヨン塗り。Shaderで輝度を筆圧・粒子のマスクとして使う。Repeat、読み取り不可、ミップマップなし、非可逆圧縮なし。
- `Assets/Resources/UI/TitleRenewal/crayon-outline-v1.png`: 透過の輪郭線。余白は画像を再サンプリングせずUV参照範囲で除去。読み取り不可、ミップマップなし、非可逆圧縮なし。

追加ファイル:

- `Assets/Scripts/TitleCrayonSurface.cs`
- `Assets/Scripts/TitleCrayonSurfaceProfile.cs`
- `Assets/Resources/UI/TitleRenewal/TitleCrayonSurface.shader`
- `Assets/Resources/UI/TitleRenewal/CrayonSurface.asset`
- `Assets/Scripts/TitleSketchbookAmbient.cs`

変更ファイル:

- `StageLoader.cs`: タイトル限定で3床に適用。
- `TitleSketchbookController.cs`: タイトルの装飾コンポーネントを取り付ける。
- `TitleRenewalReviewExporter.cs`: 変更前比較、3案、長短・厚み違い、5解像度、5演出、Collider維持・通常ステージ除外の確認。
- 31言語JSONと `Tools/Localization/TitleRenewalTranslations.json`: 操作案内のみ。

## Inspectorの調整

Projectビューで `Assets/Resources/UI/TitleRenewal/CrayonSurface.asset` を選択する。Editorのプレイ中は変更を表示に反映する。

| パラメータ | 内容 |
| --- | --- |
| Base Color / Outline Color | 塗り・輪郭の色 |
| Outline Width | ワールド単位の輪郭幅 |
| Contour Variation | 輪郭の微小な変化 |
| Stroke Size | ワールド単位の筆跡サイズ |
| Fill Density | 塗りの濃さ |
| Pressure Variation | 筆圧・塗りムラの強さ |
| Grain | 紙の目による塗り残し |
| Bleed | はみ出しの範囲 |
| Texture Variation | 素材参照位置のバリエーション |
| Fill / Outline Texture | 使用画像 |
| Outline Texture Rect | 輪郭画像の実体UV範囲 |

3案比較では共有assetを変更せず、Rendererへの値だけを弱め／標準／強めに変えている。

## 検証・負荷・制限

- Unity 6000.1.2f1で実起動。床・装飾比較は19枚、14項目に合格、検出問題0。元の作業中Unity Editorは終了していない。
- 長い床16、短い足場2.15、別の足場5.6について実画面を撮影。別途幅2／6／11、厚み0.25／0.8／1.5の描画専用サンプルを生成して3案を撮影。サンプルはEditor検証限定で、ゲームには出ない。
- 指定5解像度1920×1080、1280×720、2560×1440、1920×1200、2560×1080を確認。
- 元のBoxCollider2Dが残り、サイズが変わらないことを検査。1-1へ遷移したあと実験コンポーネントが0個であることを検査。共通StageObjectFactoryの差分なし。
- 31言語の1221 IDの整合検査に合格。各種操作・画面遷移の再検証は `Artifacts/TitleCrayon20261205/regression/review.json` を参照。
- 有効な床Rendererは21個から3個へ減少。新しいテクスチャ2枚の実測常駐量は24,181,820バイト（約23.1MiB）。製品実行時の素材値更新は初期生成時のみ。EditorだけInspectorの即時プレビュー用に毎フレーム更新する。
- Shaderは1パス、主に5回のテクスチャ参照。画面全体のポスト処理、追加カメラ、RenderTextureは製品には追加していない。GPU時間の厳密な比較は未実施。Renderer減少だけを根拠に高速化したとは断定しない。
- ランダム演出は最大2個を再利用し、継続的なInstantiate／Destroyを避ける。5種の実画像は撮影して確認した。

ログ: `.tmp/title-renewal-20261205/floor-final.log`、`floor-regression.log`。Steamアップロード・コミット・プッシュは今回行っていない。

## 将来の展開

承認後、ステージのテーマに合う別Profileを作り、対象ステージの生成完了後に必要な矩形床へ明示的に適用する。先に曲線・連結地形・氷などの専用表現、危険物、同期、負荷を確認する。この試作は回転した矩形には追従するが、フリーハンド地形・connectedRectsの連結外周までは対応していない。その形状への展開には、境界距離／外周UV生成が別途必要。無条件にすべての床へ適用する実装にはしていない。
