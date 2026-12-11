# Mac対応設計書 — Music Software P1

| 項目 | 内容 |
|---|---|
| 文書番号 | DOC-07 |
| 版数 | 1.5 |
| 作成日 | 2026-12-09 |
| 対象 | Mac 版の追加（Windows・Mac の両方のインストーラーを用意する） |
| 関連文書 | [01_基本設計書](01_基本設計書.md) / [02_詳細設計書](02_詳細設計書.md) / [リリース手順](リリース手順.md) / [インストール手順](インストール手順.md) / [インストール手順 Mac 版](インストール手順_Mac.md) |

---

## 1. 目的と範囲

### 1.1 目的

知人から「Mac でも使いたい」との声があったため、Windows 版と同じ機能を Mac でも使えるようにし、Windows 用・Mac 用の両方のインストーラーを GitHub Releases で配布する。

### 1.2 利用者

本人と知人（非商用）。Mac の動作確認は Mac を持つ利用者が行う（開発環境には Mac の実機がないため）。

### 1.3 決定事項（2026-12-09 本人決定）

| 項目 | 決定 |
|---|---|
| 方式 | 画面を WPF から Avalonia（Windows・Mac 共通の画面技術）へ段階的に移植する。移植中も Windows は今の WPF 版を配布し続け、全画面がそろった時点で両 OS を Avalonia 版に切り替える |
| 署名 | 署名なし（Apple の公証もしない）。Mac では初回起動時に利用者が許可する手順を案内する |
| 進め方 | 5 段階に分け、段階ごとに PR を作る（5章） |

### 1.4 対象の Mac

| 項目 | 内容 |
|---|---|
| OS | macOS 14 以降（.NET 10 の対応範囲に合わせる。段階4で再確認する） |
| チップ | **Intel（`osx-x64`）は必須**（2026-12-09 判明：利用者の Mac は MacBook Air 2020 の Intel 版。macOS 15 が上限の見込み）。Apple シリコン（`osx-arm64`）も作る |

---

## 2. 現状の Windows 依存の洗い出し

ロジック層（`MusicSoftware.Core`・`MusicSoftware.Audio`・各モードのロジック、約5万行）は `net10.0` で、Windows に依存しない。Mac でもそのまま動く見込み。

Windows に依存しているのは次のとおり（2026-12-09 時点の main）。

| No | 部分 | 場所 | 使っている Windows の仕組み | Mac での扱い（3章） |
|---|---|---|---|---|
| W-01 | 画面全体 | `MusicSoftware.App`、`MusicSoftware.Shared.Wpf`、各 `*.Views`（約1.4万行、XAML 28枚） | WPF | Avalonia へ移植 |
| W-02 | パネルのドッキング | `App/Docking`、`MainWindow.xaml` | AvalonDock | Dock.Avalonia へ置き換え |
| W-03 | 音声出力 | `Shared.Wpf/Audio/WasapiAudioOutput.cs` | WASAPI | Mac は PortAudio（CoreAudio） |
| W-04 | 音声入力（録音） | `Shared.Wpf/Audio/WasapiAudioInput.cs` | WASAPI | Mac は PortAudio（CoreAudio） |
| W-05 | 出力・入力デバイスの一覧 | 同上 | MMDeviceEnumerator | PortAudio のデバイス一覧 |
| W-06 | MIDI 入力 | `Shared.Wpf/Midi/NAudioMidiInput.cs` | NAudio MidiIn（winmm） | Mac は CoreMIDI |
| W-07 | 音声ファイルの読み込み（MP3・AAC/M4A 等） | Player・Browser・Sampler・AudioEdit・Sequencer の `Platform` / `Devices` | Media Foundation | WAV は NAudio の共通部分、MP3・M4A 等は macOS 付属の変換機能（3.4） |
| W-08 | MP3 書き出し | `Sequencer.Views/Platform/MediaFoundationMp3Encoder.cs`、Recorder | Media Foundation | 3.5 |
| W-09 | スマホ取り込みの m4a→WAV 変換 | `App/PhoneImport/MediaFoundationConverter.cs` | Media Foundation | W-07 と同じ |
| W-10 | VST3 プラグイン（TONE3000） | `Shared.Wpf/Audio/Vst3/` | Windows の VST3 読み込みと user32 の窓 | Mac 版では外す（4章） |
| W-11 | ごみ箱へ移す | `Recorder.Views/Platform/WindowsRecorderPlatform.cs` | shell32 | Mac のごみ箱（`~/.Trash`）へ移す |
| W-12 | フォルダを開く | `Player.Views/Devices/ExplorerLauncher.cs` | explorer.exe | `open` コマンド |
| W-13 | タイトルバーを暗くする | `Shared.Wpf/Theme/WindowTheme.cs` | dwmapi | Avalonia の機能で行う（Mac は不要） |
| W-14 | 楽譜の印刷 | `Sequencer.Views/Controls/ScorePrinter.cs` | WPF の印刷 | Avalonia には印刷機能がないため PDF に書き出す（4章） |
| W-15 | 同梱ツール | `build/Get-YouTubeTools.ps1`（yt-dlp・ffmpeg・Deno の .exe） | Windows 用の実行ファイル | Mac 用を取得するスクリプトを追加（3.6） |
| W-16 | VC++ ランタイムの確認・同梱 | `Player/Separation/VcRuntimeCheck.cs`、`build/Copy-VcRuntime.ps1` | Windows 専用 | Mac では不要（確認を飛ばす） |
| W-17 | データの保存場所 | 各モードの `Environment.GetFolderPath(...)` | `%APPDATA%` 等 | 保存場所を1か所にまとめて OS ごとに決める（3.7） |
| W-18 | ショートカット | キー割り当て全般 | Ctrl キー前提 | Mac では Ctrl を ⌘（Command）に読み替える（3.10） |
| W-19 | インストーラー・自動更新 | `.github/workflows/release.yml` | windows-latest で `win-x64` を作成 | macOS の実行環境で Mac 版も作成（6章） |

Sentry（クラッシュ報告・意見送信）、ONNX Runtime（パート分離・採譜）、MeltySynth（GM 音源）、TagLibSharp、QRCoder、スマホ取り込みの受信サーバーは Mac でも動く部品なので変更しない。

---

## 3. 方式

### 3.1 画面：Avalonia

| 項目 | 内容 |
|---|---|
| 採用技術 | Avalonia 12（MIT、Windows・Mac・Linux 共通） |
| ドッキング | Dock.Avalonia 12（MIT）。今の配置（Eclipse 風、素材ブラウザの小窓化）と同じ動きにする |
| 移植のしかた | XAML と画面の後ろのコード（code-behind）を Avalonia の書き方へ写す。ViewModel（ロジック層）はそのまま使う。WPF と Avalonia は XAML の書き方が近いので、作り直しではなく書き換えで済む部分が多い |
| 自前の描画部品 | ピアノロール、楽譜、オートメーション、テイクレーン等の自前描画（`OnRender`）は Avalonia の `Render(DrawingContext)` へ書き換える |
| 見た目 | DAW 風（ダーク）のテーマと KnobControl を Avalonia 用に作り直し、今と同じ見た目にする |

### 3.2 音声の入出力：OS ごとに切り替え

`IAudioOutput`・`IAudioInput`・`IMidiInput` は既に共通インターフェースになっているので、実装を OS ごとに用意し、起動時に選ぶ。

| 区分 | Windows | Mac |
|---|---|---|
| 出力 | 今の WASAPI 実装（変更しない） | PortAudioSharp2（MIT、PortAudio 本体同梱）。中身は CoreAudio |
| 入力 | 今の WASAPI 実装 | 同上 |
| MIDI 入力 | 今の NAudio MidiIn | CoreMIDI を直接呼ぶ小さな実装 |

内部形式（48kHz・ステレオ・32bit float）と共通ミキサーの仕組みは変えない。

### 3.3 新しく作るプロジェクトと約束事（段階2で作成）

OS ごとに違う部品の「約束事（インターフェース）」は、ほかの共通の約束事と同じく Core・Audio に置き、実装を OS ごとのプロジェクトに置く（初版の `MusicSoftware.Platform` プロジェクトは作らず、Core・Audio にまとめた）。

| 置き場所 | 中身 |
|---|---|
| `MusicSoftware.Core/Platform` | `OsInfo`（OS の判別）、`AppPaths`（保存場所、3.7）、`IDesktopShell`（ファイルを見せる・ごみ箱へ移す） |
| `MusicSoftware.Audio/Platform` | `IAudioFileReaders`（音声ファイルを開く。編集用と再生用）、`BasicAudioFileReaders`（WAV・AIFF だけ。既定）、`IMp3FileEncoder`、`IAudioOutputDevice`・`IAudioInputDevice`・`IMidiInputDevice`（アプリが開閉するデバイス）、`PlatformServices`（OS ごとの部品のまとめ） |
| `ModeContext` | `AudioFiles`・`Mp3Encoder`・`DesktopShell` を追加（指定しなければ WAV・AIFF のみ／MP3 なし／ファイル操作なし） |
| 各モードのロジック | `Platform*`（`PlatformAudioClipDecoder`・`PlatformSampleFileDecoder`・`PlatformAudioFiles`・`PlatformAdapters`・`PlatformAudioDecoders` など）。各モードの約束事を上の部品で実装する。WPF 版・Avalonia 版の画面の両方から使う |
| `MusicSoftware.Platform.Windows`（`net10.0-windows`、WPF なし） | 今まで `Shared.Wpf`・各 `*.Views`・App にあった WASAPI・NAudio MidiIn・Media Foundation・エクスプローラー・ごみ箱の実装を移した（動きは変えない）。`WindowsPlatform.Create` でまとめて作る |
| `MusicSoftware.Platform.Mac`（`net10.0`） | PortAudio（`PortAudioOutput`・`PortAudioInput`）、CoreMIDI（`CoreMidiInput`）、afconvert（`MacAudioFileReaders`・`AfconvertWavConverter`）、Finder・ごみ箱（`MacDesktopShell`、ごみ箱は NSFileManager）。`MacPlatform.Create` でまとめて作る |

段階3で作るもの：

| プロジェクト | 対象フレームワーク | 中身 |
|---|---|---|
| `MusicSoftware.Shared.Avalonia` | `net10.0` | Avalonia 用の共通部品（3.12）。段階3の PR 1a で作成 |
| `MusicSoftware.App.Avalonia` | `net10.0`・`net10.0-windows` | Avalonia 版のシェル（起動・メイン画面・ドッキング・自動更新）。`net10.0-windows` のビルドは `WindowsPlatform`、`net10.0` のビルドは `MacPlatform` を使う。段階3の PR 1b で作成 |
| 各モードの `MusicSoftware.<モード>.Avalonia` | `net10.0` | 各モードの Avalonia 画面（`src/Modes/<モード>/` に置く） |

段階5で WPF 版（`MusicSoftware.App`・`Shared.Wpf`・各 `*.Views`）を削除し、Avalonia 版の名前を元の名前に戻すかは段階5の時点で決める。

### 3.4 音声ファイルの読み込み（Mac）

各モードで別々に持っている読み込み処理（`IAudioDecoder`・`IAudioClipDecoder`・`ISampleFileDecoder`・`IAudioFileOpener` 等）の中身を `MusicSoftware.Platform` の1つの読み込み処理にまとめ、各モードはそれを呼ぶ形にする。

| 形式 | Mac での読み込み |
|---|---|
| WAV・AIFF | NAudio の OS に依存しない部分で読む |
| MP3・M4A/AAC・その他 | macOS に最初から入っている `afconvert`（`/usr/bin/afconvert -f WAVE -d LEF32`）で一時 WAV に変換してから読む（追加の同梱物や許諾の問題がない）。一時 WAV は `一時フォルダ` に作り、閉じたときに消す |

スマホから受け取った m4a などは afconvert で 16bit の WAV（`-d LEI16`）に変える。ファイルを開くダイアログの形式は、Mac が読めない WMA を除く（wav・mp3・flac・m4a・aac・aiff・aif・caf）。

### 3.5 MP3 の書き出し（Mac）

Mac には MP3 を作る仕組みが入っていない。次のどちらかにする（段階2で本人に確認する）。

- 案A：Mac 版では MP3 書き出しを外し、WAV（と対応済みの他形式）だけにする。
- 案B：LAME（LGPL、MP3 作成の定番）を別のプログラムとして同梱して使う。

### 3.6 同梱ツール（YouTube 取り込み）

| ツール | Mac での入手先 |
|---|---|
| yt-dlp | 公式の `yt-dlp_macos`（Apple シリコン・Intel 両用） |
| Deno | 公式の macOS 用（arm64 / x64） |
| ffmpeg | Mac 用の LGPL 版の配布元がない（Windows で使う BtbN の配布は Windows・Linux のみ）ため、ffmpeg.org の公式ソース（`ffmpeg-<版>.tar.xz`）を FFmpeg のリリース署名鍵（指紋を固定）で確かめてから、`build/build-ffmpeg-mac.sh` で組み立てる（2026-12-09 本人決定）。GPL・nonfree を無効、外部ライブラリの自動検出を止め（ランナーの Homebrew の GPL 部品が入らないように）、静的リンクで ffmpeg・ffprobe だけを作る。できあがりの license 行が LGPL でなければ止める |

取得スクリプトは `build/Get-YouTubeTools.ps1` を変えず、Mac 用の `build/get-youtube-tools-mac.sh` を新しく作る（yt-dlp・Deno は公式のチェックサムで確認、ffmpeg は上の組み立て結果を置く）。実行ファイル名は Mac では拡張子なし（`YouTubeToolPaths.FromFolders` に OS を渡す。省くと Windows の名前）。

Mac の ffmpeg には MP3 の作成部品（LAME）を入れないため、YouTube 取り込みの「音声（MP3）」は Mac では使えない（M4A・MP4 は使える）。

### 3.7 データの保存場所

各所に散らばっている `Environment.GetFolderPath(...)` を `MusicSoftware.Platform` の保存場所クラス1つにまとめる。Windows の場所は今と同じにする（既存の設定・プリセットがそのまま使える）。

| データ | Windows（変更なし） | Mac |
|---|---|---|
| 設定・プリセット・キット等 | `%APPDATA%\MusicSoftwareP1\` | `~/Library/Application Support/MusicSoftwareP1/` |
| ログ・AI モデル・更新された yt-dlp | `%LOCALAPPDATA%\MusicSoftwareP1\` | `~/Library/Application Support/MusicSoftwareP1/local/`（ログは `~/Library/Logs/MusicSoftwareP1/`） |
| 録音・ダウンロード・パート分離・スマホから | `ミュージック\MusicSoftwareP1\…` | `~/Music/MusicSoftwareP1/…` |

### 3.8 MIDI 入力（Mac）

CoreMIDI を直接呼ぶ（追加の同梱物なし）。届いたパケットの一覧（MIDIPacketList）は、Apple シリコンでは次のパケットが4バイト境界にそろえられ、Intel ではそろえられない（Apple の MIDIPacketNext と同じ計算）。バイト列はランニングステータスに対応して1つずつのメッセージに分け、Windows 版と同じ `MidiMessageParser` で読む。システムエクスクルーシブ・システムコモン・リアルタイムは使わない。

### 3.9 マイクの許可（Mac）

macOS は録音の前にマイクの使用許可を利用者に求める。アプリの Info.plist に `NSMicrophoneUsageDescription`（使う理由の文）がないと許可を求められず録音できないため、段階4のパッケージ作成で入れる。Info.plist は `build/mac/Info.plist.template` から `build/mac/make-info-plist.sh` が版数と実行ファイル名を入れて作り、`vpk pack --plist` に渡す。さらに、署名（Hardened Runtime）のもとでマイクを使うには権限 `com.apple.security.device.audio-input` が要り、vpk の既定の権限には含まれないため、`build/mac/MusicSoftware.entitlements` を `--signEntitlements` に渡す。

### 3.12 Avalonia 版の共通部品（`MusicSoftware.Shared.Avalonia`）

各モードの Avalonia 画面は次の部品を使う。名前と使い方は WPF 版（`MusicSoftware.Shared.Wpf`）に合わせた。

| 部品 | 中身 |
|---|---|
| `Theme/ThemeBrushes` | 配色（`DawPalette`）のブラシ。WPF 版と同じ名前 |
| `Theme/TrackColorConverter` | トラック番号 → トラック色（濃さ `Shade`、`OneBased`） |
| `Theme/DarkTheme.axaml` | Fluent テーマの色を DawPalette に置き換えたもの。App で `StyleInclude` する |
| `Controls` | `KnobControl`・`LevelMeterView`・`SpectrumView`・`WaveformView`・`PianoKeyboardView`・`SectionPager`（WPF 版と同じプロパティ・イベント） |
| `Modes/IModeViewFactory` | モードの画面を作る約束事（`Control CreateView()`）。`PlaceholderView`・`PlaceholderModeViewFactory` |
| `Services/AvaloniaDialogService` | `IDialogService` の実装（OS 標準のファイル選択と自前のメッセージボックス `MessageWindow`）。約束事が同期のため、`ModalRunner` で画面の処理を回しながら閉じるまで待つ |
| `Services/AvaloniaUiDispatcher` | `IUiDispatcher` の実装 |
| `Input/KeyMapping` | キー名を WPF と同じ名前にし（保存したキー割り当てをそのまま使う）、Mac では ⌘ を Ctrl として扱う（3.10）。メニューの表記は Mac では ⌘・⇧・⌥ にする |

WPF 版の名前付きスタイルは、`DarkTheme.axaml` の Classes に置き換える。

| WPF 版 | Avalonia 版 |
|---|---|
| `Theme.Button` | 指定なし（すべてのボタン） |
| `Theme.TransportButton` | `Classes="transport"` |
| `Theme.RecordToggle` | `Classes="transport record"` |
| `Theme.MuteToggle`・`Theme.SoloToggle` | `Classes="small mute"`・`Classes="small solo"` |
| `Theme.SegmentRadio` | `Classes="segment"` |
| `Theme.ToolbarBand`・`Theme.Panel`・`Theme.Lcd` | Border の `Classes="toolbarBand"`・`"panel"`・`"lcd"` |
| `Theme.LcdText`・`Theme.HeaderText`・`Theme.DimText`・`Theme.ErrorText` | TextBlock の `Classes="lcdText"`・`"header"`・`"dim"`・`"error"` |
| `Theme.VerticalSeparator` | Separator の `Classes="vertical"` |
| `BoolToVisibility` | 使わない（`IsVisible` に直接バインドする） |

GroupBox は Avalonia 12 に標準で入っているものを使う。

Avalonia はビルドのときに匿名の利用統計を送る仕組みを持つため、CI では環境変数 `AVALONIA_TELEMETRY_OPTOUT=1` で止める（手元でビルドするときも同じ設定にする）。

### 3.13 Avalonia 版のシェル（`MusicSoftware.App.Avalonia`）

WPF 版の `MusicSoftware.App` と同じ役割（起動・メイン画面・ドッキング・自動更新・不具合ログ・意見送信・スマホ取り込み）を Avalonia で作る。起動の流れとシェルの ViewModel（`ShellViewModel`）は WPF 版と同じものを使う。段階3の PR 1b で作成し、Windows の配布は段階5まで WPF 版のまま。

| 部品 | 中身 |
|---|---|
| `Program`・`App` | Velopack の起動処理 → Avalonia の起動。ログ・設定・不具合ログ・`AppHost` を作り、メイン画面を出す（初回は更新内容と不具合ログ送信の同意を聞く） |
| `AppHost` | WPF 版 `App.OnStartup` の組み立てを画面から切り離したもの（デバイス・MIDI・各モード・シェル・自動更新・スマホ取り込み）。テストでは偽物のデバイスを渡す |
| `PlatformFactory` | `net10.0-windows` のビルドは `WindowsPlatform.Create`、`net10.0` のビルドは `MacPlatform.Create` |
| `ModeCatalog` | 全モードの登録。各モードの画面ができるまで「Mac 版の画面は準備中です」を出す（素材ブラウザは左のパネルとして準備中を出す）。各画面の PR はそのモードの 1 行だけを置き換える |
| `Docking/*` | Dock.Avalonia でモード画面（中央のタブ）とパネル（左・右・下）を並べる。配置は設定 ID `app.avaloniaDock` に保存する（WPF 版の AvalonDock の配置とは別に保存し、互いに読まない）。保存した配置に足りないモード・パネルは初期配置の場所に足す |
| `Views/MainWindow` | メニュー（ファイル・編集・表示・ツール・ヘルプ）、ステータスバー（出力デバイス・更新）、ドッキング、全画面表示（モード画面だけを出す）、位置と大きさの保存、キー操作の振り分け（文字入力欄ではシェルへ渡さない。パネルの中ならパネルへ渡す。切り離したウィンドウのキーもメイン画面へ渡す） |
| `Views/*Window` | 設定・キー割り当て・バージョン情報・更新履歴・更新内容・利用上の注意・意見送信・スマホから取り込み。中身の ViewModel は WPF 版と同じ |

WPF 版との違い：

| 項目 | WPF 版 | Avalonia 版 |
|---|---|---|
| メニューのショートカット表記 | Ctrl+… | Windows は Ctrl+…、Mac は ⌘…（キー割り当ての Ctrl を ⌘ として出す） |
| VST3 | 使える | 使わない（`Vst3Host` は「使えない」。Mac 対応は対象外） |
| 不具合ログ送信・意見送信・自動更新・スマホ取り込み | WPF 版の部品 | 同じ部品をリンクして使う（`CrashReporter`・`SentryFeedbackSender`・`VelopackUpdateClient`・`PhoneImportComponents`・`ShellBridge`） |

### 3.11 AI の実行（ONNX Runtime、Intel Mac）

パート分離・採譜で使う ONNX Runtime（Microsoft.ML.OnnxRuntime）は 1.24 以降 Intel Mac（osx-x64）用の本体を配布していない（1.23 系が最後）。利用者の Mac が Intel のため、Intel Mac 向けのビルドだけ 1.23.2 を使う（2026-12-09 本人決定）。Windows・Apple シリコン・Linux は 1.32.0 のまま。

| 条件（`Directory.Packages.props` の `IsIntelMacTarget`） | 使う版 |
|---|---|
| 発行で `osx-x64` を指定した（`RuntimeIdentifier` / `RuntimeIdentifiers`） | 1.23.2 |
| RID の指定なしで、ビルドする PC が Intel Mac（CI の macos-15-intel） | 1.23.2 |
| それ以外 | 1.32.0 |

1.23.2 でもプレイヤーの全テスト（パート分離・採譜を含む 879 件）が通ることを確認した。

### 3.10 キー操作

ショートカットの保存形式は変えず、Mac では表示と判定で Ctrl を ⌘ に読み替える（例：元に戻す Ctrl+Z → ⌘Z）。Mac 標準のメニュー（アプリ名のメニュー、⌘Q で終了）にも対応する。

Mac のメニューと予約キー（Issue #123）：

| 項目 | Windows・その他 | Mac |
|---|---|---|
| メニューの場所 | ウィンドウ内（`Menu`） | 画面上部のメニューバー（`NativeMenu`）。ウィンドウ内のメニューは隠す |
| アプリ名のメニュー | なし | 「Music Software P1 について」「設定…（⌘,、キー割り当てに合わせる）」「キー割り当て…」「Music Software P1 を隠す（⌘H）」「Music Software P1 を終了（⌘Q）」。Avalonia が足す英語の標準項目（Services・Hide Others・Show All・Quit）は `MacOSPlatformOptions.DisableDefaultApplicationMenuItems` で出さない |
| ファイルメニュー | 終了（Alt+F4） | ウィンドウを閉じる（⌘W）。終了はアプリ名のメニュー |
| 編集・表示・ツール・ヘルプ | そのまま | ウィンドウ内のメニューを写す（`MacMenuBar.Mirror`）。アプリ名のメニューへ移した設定・キー割り当て・バージョン情報は写さない。開く直前（`NativeMenu.NeedsUpdate`）に元のメニューの「開いた」処理を走らせて作り直すので、元に戻すの表示・操作の履歴・パネルのチェックも今の状態になる。キー割り当てを変えたら作り直す |
| キー割り当てで使えないキー（`ShortcutCatalog.Create(modes, os)`） | Alt+F4（閉じる）、Alt+F/E/V/T/H（メニュー） | ⌘Q（終了）・⌘W（ウィンドウを閉じる）・⌘H（隠す）。メニューの Alt+文字は Mac にないので使える |

終了は ⌘Q でもウィンドウの「閉じる」と同じ確認と保存（`MainWindow.OnClosing`）を通る。

---

## 4. Mac 版で外す・変える機能

| 機能 | Mac 版での扱い | 理由 |
|---|---|---|
| VST3 プラグイン（TONE3000 等） | 最初は外す（メニューに「Mac では未対応」と出す。`UnsupportedVst3Host` を使う） | Mac の VST3 は読み込み方とプラグイン画面の出し方が Windows と全く違い、別に作る必要がある。要望があれば後から追加する |
| 楽譜の印刷 | 「PDF に書き出す」に変える（PDF を開いて Mac の印刷機能で印刷できる） | Avalonia には印刷機能がない。Windows も段階5で同じ方式になる |
| MP3 書き出し | 3.5 の案A/案B（本人確認） | Mac に MP3 作成機能がない |
| YouTube 取り込み | 「音声（MP3）」だけ使えない（M4A・MP4 は使える） | 3.6 のとおり ffmpeg に MP3 の作成部品を入れないため |
| VC++ ランタイムの確認 | 行わない | Mac では不要 |

上記以外（プレイヤー、シンセ、シーケンサー、録音・エフェクト、サンプラー、オーディオ編集、素材ブラウザ、パート分離、スマホ取り込み、クラッシュ報告、自動更新）は Windows と同じに使えるようにする。

---

## 5. 段階と PR

| 段階 | 内容 | Windows 版への影響 | 完了の条件 |
|---|---|---|---|
| 1 | この設計書を追加 | なし | 本人の承認 |
| 2 | 約束事を Core・Audio に置き、`MusicSoftware.Platform.Windows` / `.Mac` を作って、音声入出力・MIDI・ファイル読み書き・保存場所・ごみ箱・フォルダを開く処理を移す。Mac 実装を追加（3.3） | 内部の置き場所が変わるだけで、動きは変えない | Windows・Linux の CI が通る。macOS の CI でロジックとMac実装の単体テストが通る |
| 3 | Avalonia 版の画面を作る（シェル→各モードの順、モードごとに PR を分けてもよい） | なし（Windows は引き続き WPF 版を配布） | Avalonia 版が Windows・Mac で起動し、全モードが表示・操作できる |
| 4 | Mac 用インストーラー（Velopack）と自動更新、Mac 用の同梱ツール、Mac 向けインストール手順 | なし | GitHub Releases に Mac 用のファイルが並び、Mac で入れて起動・更新できる（利用者が確認） |
| 5 | Windows も Avalonia 版に切り替え、WPF 版を削除 | 画面の技術が変わる（見た目・操作は同じにする） | Windows の手動テストを本人が実施し、問題がないこと |

### 5.1 移植中のほかの機能追加について

段階3〜5の間に他のスレッドが WPF の画面に機能を追加した場合、Mac 対応スレッドが Avalonia 版にも同じ変更を写す。写し漏れを防ぐため、段階3の開始時点の main からの WPF 画面の変更を段階5の前にすべて確認する。

### 5.2 他スレッドとの調整

「本番リリースと開発者リリースを分ける」スレッドが `release.yml` を変更する予定のため、段階4の `release.yml` 変更はそのスレッドの変更が main に入ってから行う。

---

## 6. 配布と自動更新

### 6.1 作り方

| 項目 | Windows（今と同じ） | Mac |
|---|---|---|
| 実行環境（GitHub Actions） | windows-latest | macos-latest（公開リポジトリは無料） |
| 発行 | `dotnet publish -r win-x64 --self-contained` | `dotnet publish -r osx-arm64`（と `osx-x64`）`--self-contained` |
| まとめ | `vpk pack`（Setup.exe・更新パッケージ） | `vpk pack`（.app を含む .pkg またはそのまま開ける .zip・更新パッケージ）。.app にはアドホック署名（無料、Apple シリコンで動かすのに必要）だけを付ける |
| 置き場所 | 同じ GitHub Release に両 OS のファイルを並べる（版数は共通） | 同左 |

段階4の調査で分かったこと（vpk 1.2.161）:

- Mac の `vpk pack` は macOS の上でしか動かない（Linux からは upload・download だけ使える）。そのため Mac 用は macOS のランナーで作る。
- 証明書を指定しないと vpk は署名をしない。アドホック署名は `--signAppIdentity "-"`（codesign の「-」）で付ける。公証（`--notaryProfile`）は指定しない。
- `--plist` で独自の Info.plist を使える（`--bundleId` とは一緒に使えない）。`--icon` には .icns が要る（`build/mac/MusicSoftware.icns`、アプリのアイコンの SVG から作成）。
- 出来上がるのは、インストーラー（`<packId>-<チャネル>-Setup.pkg`）、そのまま開ける .zip（`-Portable.zip`）、更新パッケージ。利用者には .pkg を案内する（.pkg で入れたアプリには「確認できません」の印が付かないため、許可は .pkg を開くときの1回で済む見込み）。

Intel 用はランナー macos-15-intel（2027年8〜秋に終了予定）で作る。終了後は Apple シリコンのランナーから `-r osx-x64` で発行し、ffmpeg はクロスコンパイル（`build/build-ffmpeg-mac.sh --arch x86_64`）で作る（Intel 上でのテストはできなくなる）。

### 6.3 更新のチャネル

Velopack のチャネルは OS・CPU で中身が違うものを分ける。Mac は Intel 用と Apple シリコン用でチャネルを分け、それぞれに安定版と開発者版を用意する（`UpdateChannelPolicy.GetFeed(系統, OS, CPU)`）。Windows のチャネル名は今までと同じ。

| | 安定版 | 開発者版 |
|---|---|---|
| Windows | `win` | `dev` |
| Mac（Intel） | `osx-x64` | `osx-x64-dev` |
| Mac（Apple シリコン） | `osx-arm64` | `osx-arm64-dev` |

Intel 用のアプリを Apple シリコンの Mac で（Rosetta で）動かしている場合は、アプリの CPU（Intel）で判断し、Intel 用のまま更新する。安定版は各 OS・CPU の安定版と開発者版の両方のチャネルに入れる（Windows と同じ考え方）。

### 6.2 署名なしの影響（Mac）

- 初回起動時に「開発元を確認できないため開けません」と出る。利用者が「システム設定 → プライバシーとセキュリティ」の下にある「このまま開く」を押すと、以後は普通に開ける（macOS 15 以降は右クリック→「開く」では許可できない）。
- この手順を画像つきで `docs/インストール手順.md` に追記する（段階4、既存ファイルの変更なので事前に本人へ確認する）。
- 警告をなくすには Apple Developer Program（年99ドル）で署名と公証が必要。今回は行わない（本人決定）。
- アプリ内からの自動更新で落とした更新は、ブラウザで落としたファイルと違い通常は「確認できません」の印が付かない見込み。段階4で確かめる。

---

## 7. テスト方針

基本設計書 11.1 と同じく、命令網羅・判定条件網羅・条件網羅・複数条件網羅で行う。

| 対象 | 方法 |
|---|---|
| 保存場所・OS ごとの実装の選び方・Ctrl/⌘ の読み替え・`afconvert` の呼び出し方など、OS で分かれる判定 | OS を引数で渡せる形にし、Linux・Windows の単体テストで全分岐を通す。複合条件は `docs/tests/Mac対応_テスト仕様書.md` に MCC 表を書く |
| PortAudio・CoreMIDI・`afconvert` を実際に使う部分 | GitHub Actions の macOS 環境（Intel：macos-15-intel、Apple シリコン：macos-latest）で自動テスト（音の出るデバイスがないため、デバイス一覧と変換を中心に確認）。CI（ci.yml）の `mac-build-and-test` |
| Avalonia の画面 | Avalonia の画面テスト（ヘッドレス）で各モードの画面が開けることを Linux で確認 |
| 実機 | Mac での手動テスト項目を `docs/tests/Mac対応_テスト仕様書.md` に用意し、Mac を持つ利用者が実施 |

---

## 8. 未決事項

| No | 内容 | 決める人・時期 |
|---|---|---|
| U-01 | 利用者の Mac のチップ | 解決（2026-12-09、Intel。Intel 版は必須） |
| U-02 | Mac 版の MP3 書き出し | 解決（2026-12-09、Mac では外す。MP3 書き出しは「使えない」扱い） |
| U-03 | Mac 用 LGPL 版 ffmpeg の入手先と、見つからない場合の YouTube 取り込みの扱い | 解決（2026-12-09、公式ソースから自前で組み立てる。3.6） |
| U-04 | Mac の手動テストを誰がいつ行うか | 本人 |

---

## 9. 改版履歴

| 版数 | 日付 | 内容 |
|---|---|---|
| 1.0 | 2026-12-09 | 初版 |
| 1.1 | 2026-12-09 | 段階2の実装に合わせて更新（1.4 利用者の Mac は Intel、3.3 約束事の置き場所、3.4 afconvert の使い方、3.8 MIDI、3.9 マイクの許可、3.11 Intel Mac の ONNX Runtime、7章 macOS の CI、U-01・U-02 解決） |
| 1.2 | 2026-12-09 | 段階3の PR 1a（共通部品）に合わせて更新（3.3 App.Avalonia の対象フレームワーク、3.12 共通部品とスタイルの対応） |
| 1.3 | 2026-12-09 | 段階4の調査と実装に合わせて更新（3.6 Mac の同梱ツールと ffmpeg の組み立て、3.9 Info.plist と権限、4章 YouTube 取り込み、6.1 vpk の Mac の扱い、6.3 更新のチャネル、U-03 解決） |
| 1.4 | 2026-12-09 | 段階3の PR 1b（シェル）に合わせて更新（3.13 Avalonia 版のシェル） |
| 1.5 | 2026-12-11 | Mac のメニューを画面上部のメニューバーへ、予約キーを OS ごとに（3.10、Issue #123） |
