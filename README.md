# CoffeeEagle

CoffeeEagle は、PC版 EAGLE のライブラリを Android から軽く閲覧するための非商用ビューアです。

## 方針

PC版は作りません。正本管理、編集、タグ付け、サムネイル生成は既存の EAGLE PC版に任せ、Android版は Google Drive などで同期済みの .library フォルダを読み取る専用ビューアとして作ります。

設計の入口は [docs/DESIGN_INDEX.md](docs/DESIGN_INDEX.md) です。詳しい方針は [DESIGN.md](DESIGN.md) に整理しています。

運用メモ:

- [Android Signing and Cross-PC Update](docs/ANDROID_RELEASE.md)
- [Google Drive Credentials](docs/GOOGLE_DRIVE_CREDENTIALS.md)

## 現在の実装

- Android専用 .NET MAUI Reader: src/CoffeeEagle.Reader
- EAGLE .library フォルダを Android のフォルダ選択から追加
- Google Drive Provider上の指定 .library フォルダを追加
- Google Drive API + OAuthで指定フォルダIDの .library を追加
- 初回だけ images/*.info/metadata.json を分類し、以後は mtime.json と保存済み同期状態から追加・変更分だけを再読込
- 削除済みアセットの除外、物理削除の反映、更新中の全体進捗バー
- ライブラリ切り替え、フォルダ切り替え、タグ選択
- 名前部分一致検索、#タグ 検索
- EAGLE側のサムネイルを使ったグリッド表示
- 全画面ビューアで左右スワイプ移動
- Androidネイティブプレイヤーによる動画再生
- 起動時にアプリアイコンを拡大・フェードアウトして本棚へ遷移
- 索引の更新後、選択中ライブラリの確認済みファイルを既定ですべて端末内へ自動キャッシュ（ファイル単位で除外可能）
- キャッシュ済みの現在版はオフライン閲覧・再生にも使用し、更新差分・容量不足・中止と再試行の状態を表示
- 音声の明示的なオフライン保存、容量上限、端末内コピーの削除
- 選択した音声をWear OSへ転送し、WatchとBluetoothイヤホンだけで再生（実機確認手順は下記）
- 同名のLRC歌詞をスマホ・Watchで再生時刻に合わせて表示、音声と一緒にオフライン保存（[配置と使い方](docs/LYRICS.md)）
- ファイルごとのWatch同期対象をスマホに記憶し、手動でまとめて転送
- Watchのサムネイル一覧、再生位置のシークバー、メディア音量調整

Pixel Watch連携の使い方・対応範囲・検証状況は [Watch Offline Audio](docs/WATCH_AUDIO.md) を参照。
通常ファイルの端末キャッシュと明示的な音声持ち出し保存の違いは [Phone File Cache](docs/PHONE_FILE_CACHE.md) を参照。

## スマホでの操作（Reader 0.2.11）

本棚の上部で検索、フォルダ・タグの選択、列数の変更（2〜5列）ができます。画面下の「ライブラリ」で追加・切り替えと種類別の件数を確認できます。「端末キャッシュ」には閲覧用ファイルの保存状況と次回の自動保存対象を分けて表示します。「音声・Watch」は持ち出し用の保存と転送に使います。

### フォルダやタグを選ぶ前に中身を見る

1. 本棚の「フォルダ」または「タグ」をタップします。候補ごとに、選んだ場合の件数と最初の3枚が並びます。4件以上ある行は、画像を左にスワイプして続きを、右にスワイプして前の画像を確認できます。上の検索欄は候補名を探すために使います。
2. 行の左側のチェック欄・名前・件数をタップして選択します。画像を横に動かしても選択は変わりません。フォルダとタグを切り替えながら条件を組み合わせます。子フォルダの作品も含み、タグを複数選ぶと、すべてのタグが付いた作品に絞り込まれます。結果の例は下部に最大5枚表示します。
3. 「○件を表示」で本棚に反映します。閉じるか戻ると変更を取り消せます。「クリア」はフォルダとタグの選択を両方外し、本棚の検索語は残します。

プレビューには、端末キャッシュと本棚で読み込んだ一時保存画像を使います。動画は既存の表紙を優先し、表紙がなくても端末に動画本体がある場合は映像から静止画を取り出します。プレビューのために Drive へアクセスすることはありません。画像も再生可能な動画も端末にない場合や、表紙のない音声には種類別のアイコンが出ます。

Drive の認証が切れても、保存済みのファイルは端末に残ります。同じライブラリで「更新」から再接続してください。[再利用される条件と件数の見方](docs/PHONE_FILE_CACHE.md)を参照。

## Build / Update

通常の開発ビルド:

~~~powershell
dotnet build .\src\CoffeeEagle.Reader\CoffeeEagle.Reader.csproj -f net10.0-android
~~~

既存Androidアプリをどの開発PCからでも更新する場合は、同じRelease署名鍵を安全なバックアップから復元する。新しい鍵は生成しない。

~~~powershell
$env:COFFEE_EAGLE_SIGNING_SOURCE = "E:\secure\CoffeeEagle"
.\scripts\android\Restore-CoffeeEagleReaderSigning.ps1
~~~

Release APKのビルド、正本署名の検証、端末への上書き更新:

~~~powershell
.\scripts\android\Build-Install-CoffeeEagleReader.ps1 -Install -Launch
~~~

SDK/JDKは環境変数、リポジトリローカル .tools、隣接CoffeeBookの順で自動解決する。署名鍵は秘密情報なのでGit管理外であり、別PCでは正本2ファイルへのアクセスだけが別途必要になる。詳細と署名SHA-1は [Android Signing and Cross-PC Update](docs/ANDROID_RELEASE.md) を参照。
