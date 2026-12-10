# Mac対応（段階4：Mac のインストーラーと配布） テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | Mac 用の更新チャネル（`UpdateChannelPolicy.GetFeed(系統, OS, CPU)`）、取り込みツールの名前（`YouTubeToolPaths.FromFolders(…, OS)`）、Mac 用のスクリプト（`build/build-ffmpeg-mac.sh`・`build/get-youtube-tools-mac.sh`・`build/mac/make-info-plist.sh`）、リリースのワークフロー（`.github/workflows/release.yml`） |
| 関連文書 | [Mac対応設計書](../05_Mac対応設計書.md) 3.6・3.9・6章 / [リリース手順](../リリース手順.md) / [インストール手順 Mac 版](../インストール手順_Mac.md) |
| 実施日 | 2026-12-09（単体テスト・スクリプトの試験は Linux で実施） |

---

## 1. 網羅の基準

基本設計書 11.1 と同じく、命令網羅・判定条件網羅・条件網羅・複数条件網羅で行う。C# は単体テスト（xUnit）、シェルスクリプトは引数を変えた実行で全分岐を通す。

## 2. 結果の概要

| 対象 | 件数 | 結果 | 網羅 |
|---|---|---|---|
| MusicSoftware.Core.Tests（全体） | 1,023 | 全件成功 | `UpdateChannelPolicy`・`UpdateFeed` 行 100%・分岐 100%（coverlet） |
| MusicSoftware.Player.Tests（全体） | 909 | 全件成功 | `YouTubeToolPaths`・`DownloadFormats.ChoicesFor`・形式の復元の全分岐 |
| `build/build-ffmpeg-mac.sh`（3.3） | 9 | 全件期待どおり | 引数・CPU・nasm の分岐。組み立てそのものは macOS のみ（4章） |
| `build/get-youtube-tools-mac.sh`（3.4） | 9 | 全件期待どおり | 引数・ハッシュ確認の分岐。実際の取得（両 CPU）も確認 |
| `build/mac/make-info-plist.sh`（3.5） | 8 | 全件期待どおり | 引数・版数の形・置き換え漏れの分岐 |

## 3. 条件の組み合わせ

### 3.1 UpdateChannelPolicy.GetFeed(系統, OS, CPU)

判定1「OS が Mac 以外か」、判定2「開発者版か」、判定3「CPU が Arm64 か」。Mac のときは判定2×判定3 の4通り（複数条件網羅）。

| No | 系統 | OS | CPU | 判定1 | 判定2 | 判定3 | チャネル | プレリリース | 結果 |
|---|---|---|---|---|---|---|---|---|---|
| 1 | 安定版 | Windows | X64 | 真 | — | — | `win` | 含まない | OK |
| 2 | 開発者版 | Windows | Arm64 | 真 | — | — | `dev` | 含む | OK |
| 3 | 開発者版 | それ以外（Linux） | X64 | 真 | — | — | `dev` | 含む | OK |
| 4 | 安定版 | Mac | X64 | 偽 | 偽 | 偽 | `osx-x64` | 含まない | OK |
| 5 | 開発者版 | Mac | X64 | 偽 | 真 | 偽 | `osx-x64-dev` | 含む | OK |
| 6 | 安定版 | Mac | Arm64 | 偽 | 偽 | 真 | `osx-arm64` | 含まない | OK |
| 7 | 開発者版 | Mac | Arm64 | 偽 | 真 | 真 | `osx-arm64-dev` | 含む | OK |
| 8 | 定義にない値（99） | Mac | Arm64 | 偽 | 偽 | 真 | `osx-arm64`（安定版扱い） | 含まない | OK |
| 9 | 安定版 | Mac | X86 | 偽 | 偽 | 偽 | `osx-x64`（Arm64 以外は Intel 用） | 含まない | OK |

ほかに、6つのチャネル名が重ならないこと（大文字小文字を区別しない）を確かめた。既存の `GetFeed(系統)`（Windows の名前）は変えておらず、既存のテストもそのまま通る。

### 3.2 YouTubeToolPaths.FromFolders(アプリ, データ, OS)

判定「OS が Windows か」。

| No | OS | 判定 | 拡張子 | yt-dlp | ffmpeg | deno | 結果 |
|---|---|---|---|---|---|---|---|
| 1 | Windows | 真 | `.exe` | `A/tools/yt-dlp/yt-dlp.exe` | `A/tools/ffmpeg/ffmpeg.exe` | `A/tools/deno/deno.exe` | OK |
| 2 | Mac | 偽 | なし | `A/tools/yt-dlp/yt-dlp` | `A/tools/ffmpeg/ffmpeg` | `A/tools/deno/deno` | OK |
| 3 | それ以外 | 偽 | なし | 同上 | 同上 | 同上 | OK |

OS を渡さない `FromFolders(アプリ, データ)` は Windows と同じ結果になること、直接作ったときの拡張子の既定が `.exe` であることも確かめた（今の Windows 版の動きは変わらない）。

### 3.2.1 形式の選択肢（`DownloadFormats.ChoicesFor`）と保存された形式の復元

Mac の ffmpeg には MP3 の作成部品を入れないため、Mac では「音声（MP3）」を選択肢から外す。音声は「音声（M4A）」で取り込める（2026-12-09 本人了承）。

| No | OS | 保存された形式 | 定義にある | この OS の選択肢にある | 結果の形式 | 選択肢 | 結果 |
|---|---|---|---|---|---|---|---|
| 1 | Windows | MP3 | 真 | 真 | MP3 | M4A・MP3・MP4 | OK |
| 2 | Mac | MP4 | 真 | 真 | MP4 | M4A・MP4 | OK |
| 3 | Mac | MP3 | 真 | 偽 | M4A | M4A・MP4 | OK |
| 4 | Mac | 定義にない値（99） | 偽 | —（短絡） | M4A | M4A・MP4 | OK |

`ChoicesFor` は Mac で M4A・MP4、Windows とそれ以外（Linux）で全形式（`All` と同じもの）を返すことも確かめた。

### 3.3 build/build-ffmpeg-mac.sh（`--dry-run` で configure の引数を確認）

| No | 入力 | 確かめる分岐 | 期待 | 結果 |
|---|---|---|---|---|
| 1 | `--version 9.1 --arch x86_64`（ランナーと同じ CPU、nasm あり） | クロスコンパイルなし・アセンブリあり | LGPL の引数のみ、`--enable-cross-compile` なし、`--disable-x86asm` なし | OK |
| 2 | `--version 9.1.2 --arch arm64`（ランナーと違う CPU） | クロスコンパイルあり | `--enable-cross-compile --target-os=darwin` が付く | OK |
| 3 | `--arch x86_64`、nasm なし | アセンブリなし | `--disable-x86asm` が付く | OK |
| 4 | `--arch arm64`、nasm なし | Intel 以外はアセンブリの判定をしない | `--disable-x86asm` が付かない | OK |
| 5 | `--version 9` | 版数の形が違う | エラーで止まる | OK |
| 6 | `--arch i386` | CPU が違う | エラーで止まる | OK |
| 7 | `--output` なし | 出力先がない | エラーで止まる | OK |
| 8 | `--bogus` | 知らない引数 | エラーで止まる | OK |
| 9 | `--source /nonexistent` | ソースがない | エラーで止まる | OK |

configure の引数（`--disable-autodetect`・`--disable-gpl`・`--disable-nonfree`・`--disable-network` など）が FFmpeg 9.1 の configure にあることは、公式の configure の中身で確かめた。署名の確認・組み立て・LGPL の確認は macOS でしか動かないため、4章の CI で確かめる。

### 3.4 build/get-youtube-tools-mac.sh

| No | 入力・状況 | 確かめる分岐 | 期待 | 結果 |
|---|---|---|---|---|
| 1 | `--destination` なし | 出力先がない | エラーで止まる | OK |
| 2 | `--arch ppc` | CPU が違う | エラーで止まる | OK |
| 3 | `--ffmpeg` のフォルダに ffmpeg がない | FFmpeg がない | エラーで止まる | OK |
| 4 | `--x` | 知らない引数 | エラーで止まる | OK |
| 5 | `--arch arm64`（実際に取得） | Apple シリコン用の Deno | `deno` が arm64 の Mach-O、全ファイルがそろう | OK |
| 6 | `--arch x86_64`（実際に取得） | Intel 用の Deno | `deno` が x86_64 の Mach-O、yt-dlp は両用（fat） | OK |
| 7 | yt-dlp のファイルを壊す（試験用の curl） | ハッシュが合わない | 「ハッシュが一致しません」で止まる | OK |
| 8 | チェックサムの一覧に yt-dlp_macos がない | 一覧にない | 「チェックサムが見つかりません」で止まる | OK |
| 9 | Deno のチェックサムが読めない | チェックサムがない | 「Deno のチェックサムが読めません」で止まる | OK |

最後の「見つからないか実行できません」の確認は、直前で必ず実行の権限を付けるため通常は通らない（取得の失敗に備えた守り）。起動して版数を出す部分は macOS でだけ動く（4章）。

### 3.5 build/mac/make-info-plist.sh

| No | 入力 | 確かめる分岐 | 期待 | 結果 |
|---|---|---|---|---|
| 1 | `--version 0.11.0 --executable MusicSoftware` | 安定版 | 版数 0.11.0、CFBundleVersion 0.11.0 | OK |
| 2 | `--version 0.11.0-beta.3 --executable MusicSoftware.Avalonia` | 開発者版 | 表示用の版数 0.11.0-beta.3、CFBundleVersion 0.11.0 | OK |
| 3 | `--version 0.11` | 版数の形が違う | エラーで止まる | OK |
| 4 | `--version 0.11.0-rc.1` | beta 以外の後ろ付き | エラーで止まる | OK |
| 5 | `--executable "a<b"` | 名前に使えない文字 | エラーで止まる | OK |
| 6 | `--output` なし | 出力先がない | エラーで止まる | OK |
| 7 | `--foo` | 知らない引数 | エラーで止まる | OK |
| 8 | ひな形に知らない置き換え項目を足した写し | 置き換え漏れ | エラーで止まる | OK |

できた Info.plist は Python の plistlib で読めること（plist として正しいこと）、マイクを使う理由の文が入っていることを確かめた。Mac では `plutil -lint` でも確かめる。

### 3.6 release.yml の公開の条件（publish ジョブの if）

Mac 版のアプリ（`MAC_PROJECT`）がまだ main にない間は、Mac のジョブを飛ばして Windows 版だけを公開する（準備のジョブが `mac=false` を出す。ファイルがある／ないの両方で判定を確認済み）。公開の条件は「Windows 成功 かつ（Mac 成功 または（Mac 飛ばし かつ Mac を作らない設定））」。条件ごとの組み合わせ（Python で式を評価）:

| Windows | Mac | Mac を作る | 公開 |
|---|---|---|---|
| 成功 | 成功 | する | する |
| 成功 | 失敗・中止 | する／しない | しない |
| 成功 | 飛ばし | しない | する（Windows 版だけ） |
| 成功 | 飛ばし | する（準備の後で止まった等） | しない |
| 失敗 | どれでも | どれでも | しない |

## 4. macOS の CI・リリースで確かめること（Avalonia 版が main に入ってから）

| No | 項目 | 期待 |
|---|---|---|
| C-01 | FFmpeg を組み立てる（Intel・Apple シリコン） | 署名の確認が通り、`config.h` の license が「LGPL version 2.1 or later」、`ffmpeg -version` が動く |
| C-02 | 取り込みツールをそろえる | yt-dlp・ffmpeg・deno が起動して版数を出す |
| C-03 | `vpk pack`（アドホック署名、独自の Info.plist・権限） | .pkg・Portable.zip・更新パッケージができる |
| C-04 | 公開 | 1つのリリースに Windows と Mac（2種類×チャネル）のファイルが並ぶ |

## 5. 手動テスト（Mac 実機、利用者が実施）

| No | 手順 | 期待 | 結果 |
|---|---|---|---|
| M-D01 | Intel の Mac で `MusicSoftwareP1-osx-x64-Setup.pkg` を開く | 「開発元を確認できない」の表示が出て、「プライバシーとセキュリティ」の「このまま開く」で開ける | 未実施 |
| M-D02 | インストーラーを最後まで進める | 「アプリケーション」に「Music Software P1」が入り、起動できる（アイコンが表示される） | 未実施 |
| M-D03 | 録音を始める | マイクの許可を求められ、「許可」で録音できる | 未実施 |
| M-D04 | マイクを「許可しない」にしたあと、手順書どおりにオンにする | 起動し直すと録音できる | 未実施 |
| M-D05 | YouTube 取り込みで「音声（M4A）」「動画（MP4）」を取り込む | 保存できる（MP3 は選べない） | 未実施 |
| M-D06 | 新しい版を公開したあと起動する | 「再起動して更新」が出て、押すと新しい版で起動する（2回目の起動で警告が出ない） | 未実施 |
| M-D07 | 設定で開発者版を選び、開発者版を公開する | 開発者版に更新され、タイトルに「（開発者版）」と出る | 未実施 |
| M-D08 | Apple シリコンの Mac で `-osx-arm64-Setup.pkg` を使って M-D01〜D03 | 同じく動く（持っている人がいれば） | 未実施 |
