# 10-1 計測負荷の停止と敵探索の検証（2026-11-17）

## PC負荷について

自動Profiler収集・毎フレームのRawFrameDataView集計・繰り返しPlay Mode再起動を行っていた。UnityログのMemory consumptionは10.52→10.54GBまで増加している。記録の一部にはゼロ時間や異常な時間値があり、計測自体の負荷と再読み込み状態が混ざっている。全記録を有効なFPS比較として扱わない。Editor-prev.logにはMono/Physics2Dを含むネイティブクラッシュの記録もあったが、OS再起動やメモリ増加との直接因果はこの情報だけでは確定できない。

作成したAssets/Editor/IceProfilerCapture.cs、IceProfilerAutomation.cs、各meta、自動開始用Temp/ice-profiler-request.txtを削除した。これらによる自動記録・自動Play再開は行われない。保存済みdata/CSVはLogsに保持し、再読込・解析は実行していない。

## 残した修正

StageEnemyCharacterの突進待機で毎FixedUpdate実行していたプレイヤー全シーン検索を、StageManager.LocalPlayersの直接参照へ変更。元のオンライン条件はローカル所有者だけを対象としていたため、その範囲を維持する。非アクティブなキャラは除外。突進待機時の再探索は0.1秒間隔に制限する。突進の継続時間・速度・ホスト権限は維持した。

## 限定した検証

Tools/RunBoundedEnemyTargetCheck.ps1から、Unityを1プロセス・BelowNormal・2 CPUコア・-batchmode -nographicsで実行。Play Mode、フルProfiler、描画は使わない。ワーキングセット4GiB、プライベートメモリ5GiB、実行120秒のいずれか超過で、起動した検証プロセスだけを停止する。

EnemyTargetSearchRegression.Runの結果: コンパイルエラー0、9項目PASS。最寄りキャラ・非アクティブ除外・高さ条件・距離条件・削除後の参加者・探索間隔を確認。

400個の無関係なGameObjectを含むEdit Mode検証で、1000回の探索は旧方式1.5236ms、修正方式0.5914ms。両方の計測対象区間のスレッド割り当ては0bytes。この数値はEditor上の限定された検索処理だけの比較で、10-1全体のFPS改善率ではない。

Logs/enemy-target-search.log: PASS 9 assertions。終了コード0、検証プロセスの実行10.14秒、最大ワーキングセット409MiB、最大プライベートメモリ522MiB。終了後のUnityプロセスなし。最初の試行はテスト用キャラの必須Collider不足で失敗し、BoxCollider2Dを追加したテストで成功した。

現時点では、実際の10-1全体でカクつきが解消したとの判定は行っていない。重い自動計測を再開せず、この修正を通常プレイで確認する段階。
