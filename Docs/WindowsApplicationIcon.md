# Windowsアプリケーションアイコン（2026-11-29）

## 変更

Steamクライアント側には既にNICO DRAWの青い顔のアイコンが設定されていた。一方、UnityのPlayer Settingsは既定アイコン・Standalone用アイコンとも未設定で、WindowsプレイヤーがUnityの既定画像を使用していた。

既存の`D:/04_game/NICO DROW/image/ショートカットアイコン.png`を、そのまま`Assets/Art/UI/NicoDrawAppIcon.png`へ取り込んだ。画像は1024×1024の透過PNG。AI生成や画像内容の変更は行っていない。

`WindowsApplicationIcon.Apply`が2Dテクスチャ・透過・ミップマップなし・非圧縮として読み込み、PlayerSettingsの既定アイコンへ設定する。このUnity 6000.1.2f1環境ではStandaloneのアイコンサイズ一覧が空で、Windowsは既定アイコンを使用する。Standalone用の枠が存在する環境ではそちらにも設定する。

プロジェクトのPlayer Settingsにも画像のGUIDを保存した。Editor起動時の遅延処理と、`WindowsBuildMenu.ApplyPlayerSettings`から適用するため、今後のWindowsビルドでもUnityの画像へ戻らない。

API： [Unity PlayerSettings.SetIcons](https://docs.unity3d.com/ja/6000.0/ScriptReference/PlayerSettings.SetIcons.html)。

## 配信と確認

- 製品版App **5090120** / Depot **5090121** / **default**へ反映済み。
- Build **27003937**、Depot Manifest **3960620866183498058**。
- 成果物：`Builds/NICO DRAW Steam Product Icon 20261129/`。
- 製品版IL2CPP・全45ステージ・配布前検査が成功。最終ビルドのC#コンパイルエラー0件。
- EXEに埋め込まれたアイコンを抽出し、青い顔であることを目視確認した。
- Steamから27003937をインストールし、NICO DRAW.exeのSHA-256が配信成果物と一致することを確認した。
- Steamライブラリから起動し、実際のWindowsウィンドウクラスのアイコンハンドルを取得。32×32の青い顔であることを目視確認した。Windowsタスクバーが使用するウィンドウ側アイコンも変更済み。
- Steam App 5090120での初期化とEOS向けチケット生成も確認。

証跡：`.tmp/windows-icon-20261129/unity-product-icon-final.log`、`icon-live-verification.json`、`exe-icon.png`、`running-window-icon.png`、`steam-player.log`。

Windowsで古いアイコンを固定していた場合、ショートカット側のキャッシュが残ることがある。ゲーム更新後に起動し直し、必要ならタスクバーの固定を一度解除して再固定する。Steamのライブラリアイコン設定は変更していない。

空き容量確保のため、前版の生成物`NICO DRAW Steam Product Press Roster Fix 20261129`は、全ファイルのSHA-256照合後に`D:/CodexBuildArchive/PICO/20261129/`へ保管した。ソース・セーブは移動していない。
