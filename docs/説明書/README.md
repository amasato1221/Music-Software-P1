# 説明書（PDF）の原稿

新しく使う人向けの説明書（Windows 版・Mac 版の PDF）の原稿です。リリースのたびに `tools/ManualBuilder` がこのフォルダの `*.md`（この README を除く）を名前の順に読み、画面写真を入れて PDF にし、アプリに同梱します（docs/02_詳細設計書.md 2.23）。アプリでは「ヘルプ → 説明書（PDF）」で開きます。

## 書き方の決まり

- ふつうの Markdown で書きます。`#` の見出しは章（新しいページから始まり、目次に載る）、`##` は節（目次に載る）です
- モードの説明は `docs/使い方/` のページ（アプリの「ヘルプ → 使い方」と同じ文）を差し込んで使います。モードの説明を直すときは `docs/使い方/` の方を直してください

| 書き方 | 意味 |
|---|---|
| `::: include ../使い方/01_プレイヤー.md` | そのファイルを差し込む（先頭の `# 見出し` の行は除く） |
| `::: windows` ～ `:::` | Windows 版だけに載せる |
| `::: mac` ～ `:::` | Mac 版だけに載せる（入れ子にはできない） |
| `::: screen 01_プレイヤー 見出し` ～ `:::` | 画面写真を入れる。中の行は `番号 目印 説明`（目印の部品を番号付きの枠で囲む） |
| `{{Ctrl}}` `{{Alt}}` | Windows は Ctrl・Alt、Mac は ⌘・option |
| `{{OS}}` `{{版}}` | Windows／Mac、表紙と同じ版（例 0.14.0） |
| `::: versions 版ごとの機能.txt` | 版ごとの機能の一覧表（縦＝版、横＝機能、◯△✕）を入れる。1 行で書き、閉じの `:::` は要らない |

- 目印は機能ツアーの目印（`src/MusicSoftware.Core/Help/FeatureTour.cs` の `TourTargets`）と同じ文字列です。写真に写っていない目印は枠を描かず、警告を出します
- 画面写真は自動のテストが撮ります。Windows 版は `tests/MusicSoftware.App.PreviewTests`（`TestResults/theme-previews/`）、Mac 版は `tests/MusicSoftware.App.Avalonia.Tests` の `ManualScreenshotTests`（`TestResults/manual-shots/mac/`）。名前は両方で同じです

## 版ごとの機能の一覧（版ごとの機能.txt）

「版ごとの機能の一覧」の章の表の元です。CHANGELOG からは自動で作れないので手で直します。

- 機能を足す・変える・なくす PR では、`版ごとの機能.txt` に 1 行足すか直してください（書き方はファイルの先頭にあります）
- 新しい安定版を出すときは、`版:` の行の最後にその版を足してください（開発者版の間は、次の安定版の番号を先に足しておいてかまいません。説明書の版より新しい版の行は表に出ません）
- 1 つの表は 15 機能くらいまでにします（横向きの 1 ページに収めるため。超えたら表を分けます）
- Mac 版だけ違うとき（使えない・一部だけ）は Mac の欄を `-` や `版△` にして、Mac の補足に理由を書きます

## 手元で作るとき

```
dotnet test MusicSoftware.slnx                      # 画面写真を撮る（Windows 版の写真は Windows でだけ撮れる）
dotnet run --project tools/ManualBuilder -c Release -- --platform mac --source docs/説明書 --images TestResults/manual-shots/mac --icon src/MusicSoftware.App/Assets/app-icon.svg --pdf out/UserManual-Mac.pdf
```

Chrome（Windows は Edge でも可）が必要です。見つからないときは `--chrome` で場所を指定します。`--html` を付けると印刷前の HTML も保存します。
