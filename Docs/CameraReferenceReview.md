# 追従カメラの参考資料と適用（2026-12-03）

## 確認した資料

- Itay Keren / Untame, GDC 2015「Scroll Back: The Theory and Practice of Cameras in Side-Scrollers」
  - https://media.gdcvault.com/gdc2015/presentations/Keren_Itay_ScrollBack.pdf
  - PDF 20〜21ページ：camera-window。窓の端へ到達した分だけ画面を動かし、小さな動きによる不要なスクロールを抑える。
  - PDF 34〜35ページ：Donkey Kong Country / Super Meat Boy の lerp-smoothing。
  - PDF 68ページ：Super Smash Bros. の、最小・最大の範囲内で対象を収める zoom-to-fit。
  - PDF 70ページ：Spelunky の選択プレイヤー中心表示。別方向へ進む複数人を無制限に一画面へ収めようとしない。
- Unity公式 Cinemachine 3.1 Group Framing
  - https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/CinemachineGroupFraming.html
  - 対象群の範囲、画面占有率、Damping、Ortho Size Range。
- Unity公式 Cinemachine 3.1 Position Composer
  - https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/CinemachinePositionComposer.html
  - Dead Zone内では動かさず、外へ出た分をDamping付きで補正する。

GDC資料は各作品の挙動の分析であり、作品のソースコードや内部パラメーターの公開ではない。下記の数値を他作品の実装値と扱わない。

## NICO DRAWへの適用

| 場面 | 採用する既存の考え方 | このゲームでの動作 |
| --- | --- | --- |
| 近くで協力 | Group Framing / zoom-to-fit | キャラの実際の体のAABBと余白を収める |
| 離れすぎる | 選択プレイヤー中心表示 | 追従時の半高12を超える構図が必要なら、操作／観戦対象の周辺へ戻る |
| ジャンプ・細かい左右移動 | camera-window / Dead Zone | 横0.8・縦0.85の窓から出た分だけ目標を動かし、指数補間する |
| 再集合 | 状態切替の安定化 | 半高11以内に収まるまで自分中心を維持し、境界の往復を抑える |
| ボス・固定ギミック | region-based framing | 既存の固定カメラと入室切替を維持する |
| 地面・モニターの下端 | 領域による構図制限 | 既存の床ガイドと余白を維持し、空の床下へカメラを引っ張らない |

従来の縦の判定は「0.85未満なら止め、それ以上なら目標全体へ追従」だった。今回、窓の端を超えた量だけ補正する連続したcamera-windowへ変更した。横にも同じ処理を適用する。表示対象・ズーム上限・固定領域などのゲーム固有の選択は引き続きステージ構成に合わせる。

値はNICO DRAWの基本半高8、最大4人、16:9の可読性に合わせた調整値。ゲームの見やすさ自体を資料の実績だけで保証せず、近距離・遠距離・境界の移動と固定画面を回帰テストする。
