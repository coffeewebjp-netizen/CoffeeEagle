# Phone file cache

## Drive の接続が切れたとき

- 認証切れだけでは索引も保存したファイルも消えません。同じライブラリで「更新」を押します。Drive API の再接続を求められたら「接続」を選びます。通信が途切れた場合は復旧後にもう一度「更新」を押します。ライブラリの再登録は不要です。
- 本棚の「端末キャッシュ」を開くと、保存した索引と端末内のファイルを照合します。Drive には接続しません。件数は索引上の閲覧用ファイルを保存済みの項目数です。別のサムネイルや歌詞は数えません。元画像とプレビューの区別がつかない古い索引などでは、閲覧用ファイルが原寸画像とは限りません。「サムネイルのみ」の場合、オフラインで原寸表示や再生ができるとは限りません。閲覧中の一時ファイルや音声の持ち出し保存は別です。
- チェックは次回の自動保存対象です。チェックを外しても既存のコピーは残ります。再接続後の更新で、未保存、長さの不一致、更新日時・URI などの変更がある対象ファイルを取得します。同期結果の「保存」「再利用」は本体とサムネイルを別のファイルとして数えます。「詳細」で失敗、除外、歌詞の結果を確認できます。
- 端末移行、アプリのデータ消去やアンインストールでは本体の再取得が必要になります。接続復旧のためのデータ消去は不要です。

## 絞り込みのサムネイル

フォルダ・タグの候補と結果は、端末キャッシュと本棚での閲覧時に取得済みの画像を照合します。Drive の一時保存は現在の版とサイズが一致するファイルを参照するだけです。Android のドキュメント経由で本棚に読み込んだ画像は、読み取りが完了した小さなものをメモリに保持します（1枚2 MiB、合計8 MiBまで）。絞り込みのためにプロバイダーを開き直したり、一時保存分を「保存済み」に加えたりはしません。

動画の表紙がない場合、端末にある現在の版の動画から表示時に静止画を取り出します。処理は1本ずつで、メモリに残す静止画は合計4 MiBまでです。キャッシュの消去や形式非対応で画像を取得できないときはアイコンを使います。元の動画や EAGLE ライブラリは変更しません。

## Storage and synchronization

After the user starts a library update in the foreground and its index is saved successfully, the Reader keeps an app-private copy of every eligible indexed file in that EAGLE library. It covers indexed primary files and thumbnails for image, audio, and video entries, including files hidden by the current folder, tag, or search filter. It does not run a background index/update. Lyrics are not EAGLE index assets; matching LRC siblings are cached separately as a bounded 64 KiB sidecar.

All files are included by default. Open **端末キャッシュ** from the bookshelf to search the whole library and turn individual files off or back on. The setting belongs to that library, is written to the saved state, and remains in place across re-indexing. Turning a file off stops future automatic updates but does not delete a saved copy. Turning it back on makes it eligible on the next library update.

The files live in the app-private phone-file-cache-v1 directory. The original library remains read-only. Each copy is keyed by its provider identity and the indexed metadata stamp, provider file timestamp, size, extension, and URI. Known lengths are checked; new bytes are written to a temporary file and switched into place only after the complete read and local validation. A newer indexed revision replaces the old revision for that item. Unchanged revisions reuse the existing bytes. Lyrics keep the previous validated bytes until a new sidecar has been validated and the manifest points to it; confirmed deletion invalidates the prior lyrics.

The index metadata and later file read are separate provider operations, not an immutable snapshot. A provider can change a file after indexing and before its cache read; if the replacement has the same length and the provider exposes no revision token, the fetched bytes may not be provably identical to the indexed revision. The cache validates complete local reads and known lengths, but does not re-query every remote item or use a conditional ETag. The next foreground library update rechecks provider metadata.

The automatic cache has no per-file cap or user-configurable total quota. It checks available device space and reserves at least 16 MiB while writing. A storage-wide or authentication failure stops the pass and is shown in the sync result; an individual unavailable file is reported while the other files continue. Cancel stops the current pass, keeps completed items and retries remaining eligible items on the next update. A source entry that the indexer could not verify is skipped and remains eligible for a later retry.

Playback, thumbnails, and lyrics use only a cache revision matching the current indexed asset. If a new revision could not be saved, an older physical copy is retained as last-good data but is not presented as the current source. Ordinary browsing can then read the provider source or show its read error. Normal cache entries are independent of offline-audio-v1 and Watch targets: saving, removing, or selecting explicit offline audio does not change ordinary cache preferences or files. The phone cache and explicit offline audio payloads are excluded from Android cloud backup and device transfer; the small library index and per-file exclusion preferences remain in the app state.
