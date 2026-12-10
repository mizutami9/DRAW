# 1-1 手描きエフェクト・背景アニメーション（2026-12-05）

指示書 #8・#9 を1-1だけに追加。[確認ページ](../Artifacts/Stage11Feedback20261205/index.html)／[16秒の動画](../Artifacts/Stage11Feedback20261205/stage11-feedback-review.mp4)。無音。地形・パズル・当たり判定・SE・通信形式は変更していない。

## 実装

- 着地：既存の着地シーケンスを読み、短いクレヨンの砂ぼこり。遠隔キャラは既存受信シーケンスを読む。
- 木箱：既存Rigidbodyの接地接触・水平速度を確認。持たれている箱、空中の箱には出さず、0.32秒以上間隔を空ける。
- バネ：実発射の表示用カウンターから短い星。遠隔キャラのバネ物理は再実行せず、既存の位置同期による上向きの通過から表示を補う。0.3秒間隔で重複抑制。
- 成功：確定済みリンク状態の立ち上がりを読み、小さな星。リクエスト送信だけでは成功表示しない。
- 背景：追加した草花10点を底部支点で約1.3度揺らす。雲2点は40秒周期、左右最大0.25単位。蝶2匹は幅約0.48単位、背景順序・低い不透明度でゆっくり移動。

演出は32個のSpriteRendererを再利用。Update内で生成・破棄しない。俳優の参照更新は1秒に1度。追加のCollider・Rigidbody・通信ID・通信送信はない。SEを重ねず既存SEをそのまま使う。

## 変更ファイル

- `Assets/Scripts/Stage11PlayFeedback.cs`：演出の観測と固定プール。
- `Assets/Scripts/Stage11QuietMotion.cs`：追加装飾のみの小さな動き。
- `Assets/Scripts/Stage11ArtDirector.cs`：1-1でのみ導入し、比較表示の切替と同時に有効・無効化。
- `Assets/Scripts/PlayerController2D.cs`：既存遠隔着地シーケンスを読むgetter。
- `Assets/Scripts/JumpPad.cs`：発射結果を数える表示専用カウンター。
- `Assets/Scripts/StageGimmickLinkController.cs`：確定リンク状態の読み取りAPI。
- `Assets/Editor/TitleRenewalReviewExporter.cs`：実動作の検証・連番撮影。Editor専用。
- `Assets/Resources/UI/Stage11Feedback/landing-puff.png` とmeta：透過砂ぼこり。Unityで最大512px、Sprite、Alpha保持。

既存の `StageDecorations/CrayonSet/star`、`butterfly`、草花・雲PNGを再利用。シーン・共通Prefab・共通Material・ステージJSONは本件で変更していない。

## 素材生成

内蔵image_genを使用。CLI/APIは使用していない。独立した透過砂ぼこりスプライトを生成し、光彩を抑える修正を行った。最終保存先は上記PNG。

初回プロンプト：

> Create one production-ready transparent PNG 2D game effect sprite for a notebook crayon platformer. Subject: a small, low, horizontal landing dust puff, two or three softly scalloped curls spreading sideways from the center, airy with much unpainted transparent negative space. Real colored-pencil and wax-crayon strokes, broken dry warm ochre-gray outlines, very pale warm beige uneven fill, visible directional hand strokes. Deliberately simple readable silhouette at tiny on-screen size. It is an understated hand-drawn impact puff, not realistic smoke, no glow, no particles filling the canvas, no ground line, no scenery, no text, no character, no border. Entire motif centered within middle 70% of square canvas with generous transparent margins. True transparent background. One motif only, no sprite sheet or alternatives.

修正プロンプト：

> Edit this effect sprite. Preserve only the hand-drawn dry-crayon dust cloud silhouette and its pencil/crayon marks. Completely REMOVE all the surrounding glow, bloom, blurred haze, drop shadow and airbrushed gradients. Outside the crisp yet grainy crayon strokes and subtly filled scalloped shapes must be truly TRANSPARENT. Make interior a very lightly colored pale warm beige with visible directional dry-crayon hatching and some transparent paper gaps. No white glow, no luminous halo, no soft shadow. Flat 2D notebook doodle. Keep same composition and ample transparent margins.

## 動作・視覚確認

Unity 6000.1.2f1、隔離プロジェクト、QA専用のcompanyNameで実行。既存の編集用Unityや本来のセーブを操作していない。1280×720で各動作を撮影、1920×1080で全景を撮影。最終結果は `Artifacts/Stage11Feedback20261205/review.json`。14項目合格、例外・コンパイルエラー0件。

- 実ジャンプ後の着地、接地して動く木箱、バネ実発射、物理接触でのボタン作動を確認。
- バネは上のボタンで出現するため、検証用に既存の確定処理で出現済み状態を用意してから実発射を試した。動画は通しクリアではない。
- 草花の揺れを一周期内で確認。比較OFFで停止・既存姿勢へ復元し、表示中のエフェクトを消す。
- 遠隔着地シーケンスの入力に対し1回だけ演出が出ることを確認。通信実回線試験の代用ではない。
- 表示層のCollider・Rigidbodyは0。着地前後で地形の位置・サイズ・Colliderの署名一致。
- 1-2へ移ったとき、1-1の演出・背景アニメーションが残らないことを確認。

観測回数は着地4、箱4、バネ2、成功2。背景の可動装飾12点、蝶2匹。撮影フレームと静止画で見え方を確認し、砂ぼこりを微調整した。

## 負荷・限界

常時追加する蝶は2スプライト、動く既存装飾12点。32個の演出スプライトは非表示の待機状態を基本とする。発生頻度と寿命を制限し、物理ボディを作らない。今回の追加分に限定したGPU時間・実回線4人同時の負荷測定は未実施。

今回の変更後の通しクリア、Steam/EOS実回線の再試験は未実施。前回の4人クリア試験で記録した異常速度・終端位置比較の課題は、[既存報告](Stage11Art20261205.md)のとおり未解消。本件で解消済みとは扱わない。

## 適用範囲・復元

StageLoaderの既存 `data.id == "1-1"` 条件からのみ導入。他ステージへ展開していない。StageRoot内 `1-1 visual art director` のContextMenu **Show previous 1-1 art** で演出停止・既存表示へ戻せる。**Show improved 1-1 art** で再表示。恒久的に戻す場合は1-1専用Install呼び出しを外す。

人間による素材生成・手動配置は不要。Steamへのアップロード、コミット・プッシュは実施していない。他ステージへの展開は承認後の別工程。
