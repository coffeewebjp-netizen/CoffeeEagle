# Design Index

CoffeeEagle の設計情報を読むための入口です。
毎回すべての docs やビルド生成物を読まず、触る面だけに進みます。

## 読む順番

1. `docs/DESIGN_INDEX.md`
2. `DESIGN.md`
3. 触る機能の `docs/*.md` または `README.md`
4. 関連する C# だけ

Do not search `bin/`, `obj/`, `.tools/`, `.nuget/`, or `dist/`.
CoffeeEagle is Android-only. Do not look for a Studio/PC app.

| 作業 | 先に読む文書 | 主な実装入口 |
| --- | --- | --- |
| いまの方針 | `DESIGN.md` | `src/CoffeeEagle.Reader/` |
| 起動と機能一覧 | `README.md` | `MauiProgram.cs`, `Pages/BookshelfPage.cs` |
| `.library` 索引 | `DESIGN.md` 対象データ | `Services/EagleLibraryIndexer.cs` と `EagleLibraryIndexer.{Scan,Read,Metadata,Types}.cs` |
| Google Drive 同期 | `docs/GOOGLE_DRIVE_CREDENTIALS.md` | `Services/GoogleDriveLibraryService.cs` と `GoogleDriveLibraryService.{Auth,Scan,Http,Metadata,Types}.cs` |
| 本棚 | `DESIGN.md` | `Pages/BookshelfPage.cs` と `BookshelfPage.{Layout,Sync,Library,Menus,Types}.cs` |
| フォルダ・タグの絞り込み | `README.md` スマホでの操作 | `Pages/GalleryFilter.cs`, `Pages/GalleryFilterView.cs`, `Pages/PreviewRail.cs`, `Pages/BookshelfPage.Menus.cs` |
| 画像ビューア | `DESIGN.md` | `Pages/ViewerPage.cs` |
| 通常ファイルの端末キャッシュ | docs/PHONE_FILE_CACHE.md | Services/PhoneFileCacheService.cs, PhoneFileCacheStore.cs, PhoneFileCacheKey.cs, Pages/BookshelfPage.Sync.cs |
| 動画 / 音声 | `DESIGN.md` | `Platforms/Android/VideoPlayerActivity.cs`, `Pages/AudioPlayerPage.cs` |
| 音声の持ち出し / Pixel Watch | `docs/WATCH_AUDIO.md` | `Pages/OfflineAudioPage.cs`, `src/CoffeeEagle.Offline/`, `src/CoffeeEagle.WearTransport/`, `src/CoffeeEagle.Wear/` |
| LRC歌詞（スマホ・Watch） | `docs/LYRICS.md` | `AudioLyricsService.cs`, `LrcLyrics.cs`, `OfflineLyricsStore.cs`, `MainActivity.Lyrics.cs` |
| Pixel Watch動画の成立条件（調査・未実装） | `docs/WATCH_VIDEO_FEASIBILITY.md` | 端末デコーダー、既存の音声転送・保存、動画画面の追加条件 |
| Android 署名・更新 | `docs/ANDROID_RELEASE.md` | `.tools/`（Git 外）。鍵は再生成しない |

## 文書の役割

- `README.md` は起動・ビルド案内。
- `DESIGN.md` は Android-only 方針とデータ所有。
- `docs/ANDROID_RELEASE.md` は署名と cross-PC 更新の正本。
- `BookshelfPage` / Drive / indexer は partial 分割済み。公開型は変えず、これ以上の表面分割は機能改修が必要になるまでしない。
