# 製品版の実況・プレス向け準備（2026-11-29）

現在の製品版defaultは**Build 27003937**。27003488では別Steamアカウントの2台で基本動作を確認済み。27003768でロビー表示保持と定期処理の軽量化、27003937でWindows用の青い顔アイコンを反映した。ユーザーの意向を受け、今回の通し操作は1-1の最初のスイッチまでで区切った。参加側の停止改善の実感は軽量化後の更新での確認と区別する。[アイコン設定・配信の記録](WindowsApplicationIcon.md)。

その後、27003937の2台実機再試験で、ロビー約30秒と1-1の移動・ジャンプ約30秒を確認。ユーザーからちらつき・一瞬停止なしとの回答を得た。短時間の再現確認は問題なし。[再試験の範囲と結果](OnlineLobbyHitchFix.md#更新後の2台実機再試験)。

後続の[ロビー表示・定期負荷の修正](OnlineLobbyHitchFix.md)で作業領域を確保するため、本記録の旧成果物2個は全ファイル照合後に`D:/CodexBuildArchive/PICO/20261129/`へ保管した。以下の`Builds/`内の旧候補パスは当初の生成場所で、現在の保管先は同名のDドライブ側フォルダ。

## 発売前アクセス用キー

Steamworksのパッケージ詳細を読み取り確認した。

- パッケージ：`1763625 / NICO DRAW for Beta Testing`
- 含まれる製品版：App `5090120`
- 含まれるWindowsコンテンツ：Depot `5090121`
- 特殊設定：`リリース状態のオーバーライド: released`
- ウィッシュリストに残す：true
- 本編アプリの状態：prerelease

したがって、このパッケージの未使用キーを有効化したSteamアカウントは、本編を一般発売しなくても製品版のデフォルトブランチを利用できる。体験版やPlaytestのキーではない。

入手済みTXTは形式が正しい重複なしの100キー。キー本文はこの記録・Gitへ保存しない。ZIP／TXT全体を実況者へ渡さず、1アカウントにつき未使用キー1本を個別に渡す。オンライン4人実況なら4本必要。同じキーや同じSteamアカウントを4人で共有する運用にはしない。

キーを有効化したアカウントは通常、取り消すまでゲームを所有し続ける。自動で切れる体験時間付きキーではない。

確認ページ：<https://partner.steamgames.com/store/packagelanding/1763625>
公式説明：<https://partner.steamgames.com/doc/features/keys>

## 配信する製品版

製品版App `5090120` / Depot `5090121`を対象とする。体験版App `5231000`やPlaytest App `5230890`とは区別する。

更新前のデフォルトブランチBuild IDは`26310947`。最新ソースを検証用プロジェクトへコピーし、`WindowsBuildMenu.BuildWindowsSteamProduct`でIL2CPP・非Development・全45ステージの製品版を作成する。

今回の最新変更には、12-1／12-3のコイン移動・取得位置・取得者のホスト同期修正を含む。AIテスト専用ビルドやデモApp IDを使ったフルコンテンツ試験ビルドは配信しない。

ビルドログ：`.tmp/press-release-20261129/unity-product.log`
キー設定の読み取り記録：`.tmp/press-release-20261129/package-detail.txt`

### 今回の配信結果

- 検証済み成果物：`Builds/NICO DRAW Steam Product Press 20261129/`
- flavor：`steam-product`、App `5090120`、Depot `5090121`、IL2CPP。
- ビルド定義は`NICO_DRAW_STEAM`のみ。AI試験／デモ用の定義を含めない。
- 全45ステージとパッケージ内の翻訳を確認。配布前検査で秘密鍵、Monoアセンブリ、デバッグ用全クリア機能、IL2CPPバックアップなどの混入がないことを確認。
- Steamへのアップロード：Build **27003331**、Depot Manifest **3002600895903241027**。
- Steamworksで製品版`default`の現行Buildが**27003331**であることを確認。
- Steamから取得したアプリ情報でも、`public`がBuild **27003331**、`ReleaseState`が**prerelease**であることを確認。一般発売は行っていない。
- 前ビルド26310947からのSteam表示上の更新ダウンロード量は32.9 MB。
- 証跡：`.tmp/press-release-20261129/live-verification.json`、`steam-upload.log`、`steam-live-app-info.log`。

アップロード用SteamCMDを同じアカウントで使うと、通常のSteamクライアントが`Session Replaced`で切断されることがある。今回も発生したため、SteamCMD終了後に通常のSteamクライアントを再起動し、オンライン再接続後に製品版を更新・起動する。切断された旧クライアントでの認証失敗を最新版製品版の検証結果にしない。

## 2台のPCでの実機オンライン確認

1. PC AとPC Bで、それぞれ異なるSteamアカウントを使用する。PC Bのアカウントに製品版キー1本を有効化する。開発者アカウント以外でも発売前にインストールできることを確認する。
2. 両方のSteamライブラリで「NICO DRAW」をインストール／更新する。「NICO DRAW Demo」「NICO DRAW Playtest」を選ばない。
3. プロパティのベータ参加は両方ともデフォルトにそろえ、インストールされたBuild IDが今回配信した値と一致することを確認する。
4. 両方ともSteamライブラリから起動。ONLINEへ進み、PC Aでロビー作成、PC Bでルームコードを使って参加する。
5. 2人の表示・キャラの描画・準備完了を確認し、1-1を開始する。
6. 両方の移動・ジャンプ・描き直しを相手側で確認する。箱／鍵の持ち運び・味方の持ち上げ／投げ・ゴールへの2人集合も確認する。
7. コインの移動同期は12-3、箱から出るコインは12-1で、同じコインが同じ経路を動き、取ったコインとカウンターが両方で一致することを確認する。
8. 参加側の退出と再参加、ホスト退出時の戻り先も確認する。終了時に両方のPlayer.logとインストールBuild IDを残す。

ローカル4プロセス・Direct TCPの試験結果を、この2台・Steam/EOS実回線試験の代わりにはしない。実施前の項目は未検証として扱う。

### このPCで実機確認した範囲

- 通常のSteamクライアントを再接続し、製品版をSteamから更新した。
- インストール済みアプリのBuild IDが**27003331**であることを確認。
- Steam配信された`GameAssembly.dll`と`NICO DRAW_Data/resources.assets`のSHA-256が、アップロードした検証済み成果物と一致した。
- Steamライブラリ経由で起動し、タイトル画面を確認。App `5090120`でSteam初期化が成功し、EOS向けセッションチケットの生成・EOS接続が成功した。
- MULTI → プライベート → ルームを作る、で公開設定を非公開に切り替え、EOSの実サービスでロビーを作成できた。画面で参加者1/4、ホスト、自分、ルームコードの表示を確認。
- この時点では2台目のユーザー操作による参加を待っている。**別アカウントでのキー有効化・2台目の参加・ステージ内同期は未検証**。
- 実行ログ：`.tmp/press-release-20261129/product-latest-player.log`。起動・ロビー作成の要約：`installed-smoke-status.json`。画面：`.tmp/steam-player-smoke/press-latest-title.jpg`、`press-host-lobby-ready.jpg`。

古いインストール状態のまま、SteamCMDによるセッション切断中に起動した際はEOSの`Invalid session ticket`が出た。これは旧Build 26310947／切断中の試行として区別する。Steam再接続・Build 27003331への更新後のログでは同エラーは発生しておらず、実ロビー作成まで成功した。

### 2台での初回参加試験で見つかった問題

Build 27003331の非公開ロビーで、参加側は2人表示・READYだが、ホスト側は参加者1人のままだった。ホストのログには相手とのEOS P2P接続成立と、繰り返される接続復旧が記録されている。この試行は、参加・READY同期の成功として扱わない。

コードでは非公開ルーム用の`join_proof`がEOSロビー参加完了時の1回しか送信されていなかった。一方、ホストはその確認が通るまでメンバー一覧への追加とsession syncの送信を保留する。初回のP2P接続確立や非同期CloseConnectionが遅れ、その1回が届かないと、READYだけを再送しても承認待ちから復旧しない。

`EosOnlineBackend`で、ホストのsession syncを受け取るまで0.75秒ごとの既存セッション復旧処理から参加証明も再送するよう修正した。P2P再接続直後にも再送する。ホストのルームコード検証は維持し、承認できた際に`private_room_peer_verified`を記録する。修正版のビルドログは`unity-private-join-fix.log`。修正版での2台再試験が必要。

修正版はIL2CPP・配布前検査・全45ステージの検査を通過し、Build **27003488** / Depot Manifest **6880895181100157104**として製品版defaultへ反映した。成果物は`Builds/NICO DRAW Steam Product Press Join Fix 20261129/`。このPCもSteamで27003488へ更新し、インストール済みGameAssembly.dllが同成果物と一致することを確認して起動した。修正版の実機ログは`.tmp/press-release-20261129/product-private-join-fixed-27003488.log`。配信の証跡は`private-join-live-verification.json`。

### Build 27003488での2台実機試験結果

相手PCはユーザーが操作。ユーザーからBuild 27003488での起動を確認した。ホスト側もインストール済みBuild ID・DLLハッシュを照合済み。Direct TCPの試験用ビルドは使わず、Steamから配信された製品版とEOSの実サービスを使用した。

| 項目 | 結果 |
|---|---|
| 非公開ロビーへの参加 | PASS。両側で2人表示。ホストログに`private_room_peer_verified`を記録 |
| READY同期 | PASS。相手のREADYと、ホストを含む両者のREADYをホスト画面で確認 |
| ステージ開始 | PASS。ホストが1-1を選び、両PCで開始 |
| 相手の移動・ジャンプ | PASS。ホストが青の動作を観測し、ユーザーも赤の動作が見えると回答 |
| 描き直しの反映 | PASS。赤の頭への三角形追加を相手が確認。相手も青を描き直し、ホスト側で頭の線の追加を確認 |
| 味方の持ち上げ・投げ・着地 | PASS。通常のF入力で赤が青を持ち上げて投げ、両側で着地まで確認 |
| 相手が押すスイッチと橋 | PASS。ユーザーが青で最初のPUSHを踏み、ホスト画面でも最初の溝に橋が出たことを確認 |
| 鍵・ゴール判定までの通しクリア | 今回未実施 |
| 4台の実機接続、長時間安定性、全45ステージ | 今回未実施 |

ユーザーから「テストはどこまでやるつもり。結構いいとおもう」と範囲の相談があり、今回の実況準備確認はここで区切った。全ステージの品質保証・通しクリア完了とは扱わない。

画面記録：`.tmp/steam-player-smoke/press-fixed-two-player-lobby.jpg`、`press-ready-single.jpg`、`press-two-11-movement.jpg`、`press-two-host-redrawn.jpg`、`press-two-player-pickup.jpg`、`press-two-player-throw.jpg`、`press-two-player-landing.jpg`、`press-two-first-bridge.jpg`。確認項目の要約は`.tmp/press-release-20261129/two-pc-verification.json`。

## 実況者へ渡す情報

- 個別のSteamキー、Steamでの有効化方法、本編タイトル。
- ゲームの短い説明、協力プレイが最大4人であること、人数分のキーが必要なこと。
- 動画・生配信・収益化の可否と、公開してよい日時。制限しない場合もその旨を明記する。日時や権利条件を未確認のまま決めない。
- ストアURL、タイトルロゴ、スクリーンショット、連絡先。
- 開発中／発売前版であること、困ったときの報告先、確認用Build ID。
- 配布したキーの行番号・宛先・配布日を非公開で管理し、同じキーを二重配布しない。今回の確認ではキーの有効化・配布を自動実行していない。
