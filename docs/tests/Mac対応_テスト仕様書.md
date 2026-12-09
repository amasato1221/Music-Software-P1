# Mac対応（段階2：OS ごとの部品／段階3：画面の共通部品） テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | Mac対応設計書（DOC-07）の段階2。`MusicSoftware.Core/Platform`（`OsInfo`・`AppPaths`・`IDesktopShell`）、`MusicSoftware.Audio/Platform`（`IAudioFileReaders`・`BasicAudioFileReaders`・`AudioFileStreams`・`IMp3FileEncoder`・`PlatformServices`）、`ModeContext` の追加項目、各モードの `Platform*` 部品、`MusicSoftware.Platform.Windows`、`MusicSoftware.Platform.Mac` |
| 版数 | 1.1（6章 段階3 PR 1a を追加） |
| 実施日 | 2026-12-09 |
| 実行環境 | .NET SDK 10.0.115（Linux）/ xUnit / coverlet。Windows 用の部品は Windows の CI、Mac の機能を実際に使うテストは macOS の CI（Intel：macos-15-intel、Apple シリコン：macos-latest）で実行 |
| 実行コマンド | `dotnet test MusicSoftware.slnx --collect:"XPlat Code Coverage"` |
| 設計 | Mac対応設計書 3章・5章・7章 |

## 1. 網羅の基準

| 基準 | 意味 | 確認の方法 |
|---|---|---|
| 命令網羅（C0） | すべての文を一度は実行する | coverlet の行カバレッジ。Core・Audio の対象ファイルは 100% |
| 判定条件網羅（C1） | すべての分岐で真と偽の両方を通る | coverlet の分岐カバレッジ。Core・Audio の対象ファイルは 100% |
| 条件網羅（C2） | 複合条件の中の個々の条件が真と偽の両方になる | 3章の表の組み合わせをテストで実行 |
| 複数条件網羅（MCC） | 複合条件の中の条件の真偽の組み合わせをすべて通す | 3章の表（短絡評価で実行されない組み合わせは「―」） |

`MusicSoftware.Platform.Mac` のうち CoreMIDI・PortAudio・Objective-C を直接呼ぶ部分は Linux では動かせないため、判定を純粋な関数（`MidiByteStreamDecoder`・`MidiPacketList`・`PortAudioDevices`・`Afconvert.BuildArguments` など）に分けてどの OS でも全分岐を通し、呼び出し自体は macOS の CI の `MacOnlyTests` で確かめる。

## 2. 結果の概要

| テストクラス | 件数 | 成功 | 失敗 | 対象外 |
|---|---:|---:|---:|---:|
| Core.Tests `PlatformTests`（OS の判別・保存場所・ファイル操作を使えない環境） | 11 | 11 | 0 | 0 |
| Audio.Tests `PlatformTests`（WAV・AIFF の読み込み・拡張子の判定・サンプルへの変換・MP3 なし・既定の部品・まとめ） | 15 | 15 | 0 | 0 |
| AudioEdit・Sampler・Sequencer・Browser・Recorder・Player の `Platform*Tests` | 31 | 31 | 0 | 0 |
| Platform.Mac.Tests `MidiTests`（バイト列の分解・パケットの読み方・デバイスの選び方） | 32 | 32 | 0 | 0 |
| Platform.Mac.Tests `FilesTests`（afconvert・一時ファイル・open・ごみ箱） | 15 | 15 | 0 | 0 |
| Platform.Mac.Tests `AudioTests`（PortAudio のデバイスの選び方・録音のチャンネル数・まとめ） | 16 | 16 | 0 | 0 |
| Platform.Mac.Tests `MacOnlyTests`（macOS でだけ実行） | 6 | ― | ― | 6（Linux） |
| Platform.Windows.Tests（Windows でだけ実行） | 11 | ― | ― | Linux では対象外 |

- Core の `Platform/*.cs`、Audio の `Platform/*.cs` と `ModeContext.cs` の行（C0）・分岐（C1）はいずれも 100%。
- 全体（Linux）：Core 988件・Audio 460件・Player 879件・Synth 236件・Sequencer 1,244件・Recorder 622件・Sampler 194件・AudioEdit 160件・Browser 168件・Platform.Mac 63件（対象外 6）、すべて成功（既存のテストに失敗なし）。`dotnet build MusicSoftware.slnx --no-incremental -warnaserror` で警告 0。
- Intel Mac 用に ONNX Runtime 1.23.2 を使う構成（設計書 3.11）でも、Linux でプレイヤーのテスト 879 件がすべて成功することを確認した（`Directory.Packages.props` の版を 1.23.2 にして実行）。
- Windows・macOS（Intel・Apple シリコン）の結果は PR の CI で確認する。

## 3. 複合条件の条件網羅・複数条件網羅

### 3.1 OsInfo.Detect（`isWindows` → `isMacOS` の順に見る）

| Windows か | macOS か | 結果 | テスト |
|---|---|---|---|
| 真 | ― | Windows | (true, false)、(true, true) |
| 偽 | 真 | MacOS | (false, true) |
| 偽 | 偽 | Other | (false, false) |

### 3.2 AppPaths.Create

| OS | 結果 |
|---|---|
| MacOS | `~/Library/Application Support/MusicSoftwareP1`（設定）、その下の `local`、`~/Library/Logs/MusicSoftwareP1`、`~/Music/MusicSoftwareP1` |
| Windows / Other | 今までと同じ（`%APPDATA%`・`%LOCALAPPDATA%`・`%LOCALAPPDATA%\…\logs`・ミュージック） |

### 3.3 拡張子の判定（`IsAiff`：`.aiff || .aif`、大文字小文字を区別しない）

| .aiff か | .aif か | 結果 | データ |
|---|---|---|---|
| 真 | ― | 真 | a.aiff |
| 偽 | 真 | 真 | a.AIF |
| 偽 | 偽 | 偽 | a.wav、a |

### 3.4 素材ブラウザの長さ（`PlatformAudioFiles.GetDuration` の例外の種類、`or` でつないだ8条件）

IOException・UnauthorizedAccessException・FormatException・InvalidDataException・ArgumentException・NotSupportedException・InvalidOperationException・COMException をそれぞれ1つずつ真にして null（長さ不明）になること、どれにも当たらない例外（DivideByZeroException）は外へ出ることを確かめる。

### 3.5 Windows の MP3 変換（`IsPcm16`：`PCM && 16bit`）

| PCM か | 16bit か | 結果 | データ |
|---|---|---|---|
| 真 | 真 | 真（そのまま渡す） | 16bit PCM |
| 真 | 偽 | 偽（16bit に変える） | 24bit PCM |
| 偽 | 真 | 偽 | ADPCM 16bit |
| 偽 | 偽 | 偽 | 32bit float |

### 3.6 MIDI のバイト列の分解（`MidiByteStreamDecoder`）

| 入力 | 期待 |
|---|---|
| 0x90 60 100 | ノートオン1つ |
| 0x91 60 100 64 0（ランニングステータス） | 2つ |
| 0xC2 5 6（データ1つ、ランニングステータス） | 2つ |
| 途中に 0xF8・0xFE（リアルタイム） | 読み飛ばし、1つ |
| 0xF0 … 0xF7 の後にノートオフ | ノートオフ1つ |
| ノートオン → SysEx → データだけ | 1つ（SysEx でランニングステータスが切れる） |
| SysEx の途中で 0xB0 | コントロールチェンジ1つ |
| ノートオン → 0xF1/0xF2/0xF3/0xF6 → データだけ | 1つ（システムコモンは使わず、ランニングステータスも切れる） |
| ステータスの前のデータ | 何も出ない |

データの数（`DataLength`）：0x8n・0xBn・0xEn は 2、0xCn・0xDn は 1、0xF1・0xF3 は 1、0xF2 は 2、0xF6 は 0。

### 3.7 MIDI パケットの次の位置（`NextPacketAddress`）

| 4バイトにそろえるか | 終わりの位置 | 結果 |
|---|---|---|
| 偽 | 100 | 100 |
| 真 | 100 / 101 / 103 | 100 / 104 / 104 |

2つのパケットを並べた一覧を、そろえる・そろえないの両方で正しく読めることも確かめる。

### 3.8 PortAudio の開くデバイス（`PortAudioDevices.Resolve`）

| ID の指定 | 既定がある | 名前が一致 | その向き（出力/入力）に使える | 結果 |
|---|---|---|---|---|
| なし | 真 | ― | ― | 既定の番号 |
| なし | 偽 | ― | ― | -1 |
| あり | ― | 真 | 真 | その番号 |
| あり | ― | 真 | 偽 | -1（入力だけのデバイスを出力に指定） |
| あり | ― | 偽 | ― | -1 |

録音のチャンネル数（`InputChannels`）：希望とデバイスの最大の小さいほう、最低 1（(2,2)→2、(2,1)→1、(1,2)→1、(2,0)→1）。

### 3.9 MIDI の開くデバイス（`MidiDeviceChoice.IndexOf`、Windows 版と同じ決まり）

| デバイスがある | 名前の指定 | 一致 | 結果 |
|---|---|---|---|
| 偽 | ― | ― | -1 |
| 真 | なし | ― | 0（最初） |
| 真 | あり | 真 | その番号 |
| 真 | あり | 偽 | -1 |

## 4. macOS の CI で行うテスト（`MacOnlyTests`）

| No | 内容 |
|---|---|
| MAC-01 | afconvert で WAV → M4A にしたものを `MacAudioFileReaders` で読み戻せる（約1秒・32bit float の拡張形式をサンプルとして読める）。スマホ取り込みの変換は 16bit WAV になる |
| MAC-02 | Mac が読めないファイルは InvalidDataException |
| MAC-03 | NSFileManager でごみ箱へ移せる |
| MAC-04 | PortAudio の出力・入力デバイスの一覧を読める（既定は多くても1つ） |
| MAC-05 | 出力はデバイスがあれば開ける（存在しない名前を指定すると既定で開き直す）。なければ例外 |
| MAC-06 | CoreMIDI の一覧を読め、存在しない名前では開かない。デバイスがあれば開閉できる |

## 5. 手動テスト（Mac 実機、段階3で画面ができてから実施）

| No | 内容 | 期待 | 結果 |
|---|---|---|---|
| MM-01 | 出力デバイス（内蔵スピーカー・イヤホン）を選んでプレイヤーで再生 | 音が出る、切り替えられる | 未実施 |
| MM-02 | 録音（内蔵マイク） | 初回にマイクの許可を求められ、許可後に録音できる | 未実施 |
| MM-03 | USB MIDI キーボードでシンセを弾く | 音が出る | 未実施 |
| MM-04 | MP3・M4A を開く（プレイヤー・サンプラー・オーディオ編集） | 開ける | 未実施 |
| MM-05 | 録音ファイルを削除 | ごみ箱に入り、Finder から戻せる | 未実施 |
| MM-06 | 「フォルダを開く」 | Finder でファイルが選ばれた状態で開く | 未実施 |
| MM-07 | スマホから m4a を受け取る | WAV に変わって取り込まれる | 未実施 |
| MM-08 | シンセ（Mac版の画面）で画面の鍵盤・PC キーボード（A・W・S・E・D…、Z/X でオクターブ）を弾き、つまみを回す | 音が出て、つまみで音色が変わる。オシロスコープが動く。VST3 楽器の欄は出ない | 未実施 |
| MM-09 | シンセでプリセットを保存・削除 | 名前を聞く画面が出て保存でき、一覧から選べる。組み込みのプリセットは削除できない | 未実施 |
| MM-10 | サンプラー（Mac版の画面）で MP3・M4A を読み込み、パッドをクリック・PC キー（1234/QWER/ASDF/ZXCV）で鳴らす。波形のつまみで範囲・ループを変える | 鳴り、範囲どおりに鳴る。キットを保存して開き直せる | 未実施 |
| MM-11 | サンプラーで内蔵マイクから録音 | 録音中は「■ 停止」と時間が出て、止めるとパッドに入る | 未実施 |

## 6. 段階3 PR 1a：Avalonia の画面の共通部品（`MusicSoftware.Shared.Avalonia`）

| 項目 | 内容 |
|---|---|
| 対象 | `src/MusicSoftware.Shared.Avalonia`（色・スタイル、つまみ・メーター・スペクトラム・波形・鍵盤、セクションの切替パネル、画面スレッド・ダイアログ・メッセージ窓、キー入力の変換、モード画面の作り方の約束事と「準備中」画面） |
| 実施日 | 2026-12-09 |
| 実行環境 | .NET SDK 10.0.115（Linux）/ xUnit v2 / Avalonia.Headless 12.2.1（Skia で実際に描く）/ coverlet。環境変数 `AVALONIA_TELEMETRY_OPTOUT=1` |
| 実行コマンド | `dotnet test tests/MusicSoftware.Shared.Avalonia.Tests --collect:"XPlat Code Coverage"` |
| 設計 | Mac対応設計書 3.12 |

### 6.1 結果の概要

| テストクラス | 件数 | 成功 | 失敗 |
|---|---:|---:|---:|
| `ThemeTests`・`ThemeStyleTests`（DawPalette と同じ色、ペン、トラック色の変換、名前付きスタイルの部品を描く） | 10 | 10 | 0 |
| `KnobControlTests`（ドラッグ・Shift の細かい操作・ホイール・ダブルクリック・つかみを失ったとき） | 19 | 19 | 0 |
| `DrawingControlTests`（メーター・スペクトラム・波形の描画とシーク） | 16 | 16 | 0 |
| `PianoKeyboardViewTests`（強さ・黒鍵を先に調べる・押す／なぞる／離す・右ボタン） | 10 | 10 | 0 |
| `SectionPagerTests`（収まるとき・ページ分け・折り返し・あとから追加・幅の制限なし・空） | 7 | 7 | 0 |
| `InputAndModesTests`（キー名を WPF と同じにする・Mac の ⌘ を Ctrl として扱う・表記・繰り返し・準備中の画面） | 31 | 31 | 0 |
| `ServicesTests`（画面スレッドへの依頼・絞り込みの変換・モーダルの待ち方・メッセージ窓・ファイル選択） | 31 | 31 | 0 |
| 合計 | 124 | 124 | 0 |

- 行（C0）・分岐（C1）は自作のコードすべてで 100%。カバレッジの表で 100% にならないのは、Avalonia が `DarkTheme.axaml` から自動で作る読み込み用のコード（分岐 50%）だけ。
- `dotnet build MusicSoftware.slnx --no-incremental -warnaserror` で警告 0。既存のテストに失敗なし。
- ヘッドレスのテストでは `Ui.Run` を呼ぶたびに画面のスレッドが作り直されるため、画面の処理は 1 回の `Ui.Run` の中で終える。
- 画面のスレッドはテスト全体で一つなので、テストクラスは並行して動かさない（`CollectionBehavior(DisableTestParallelization = true)`）。並行させると Windows の CI で画面のスレッドの準備が重なって失敗した。

### 6.2 KeyMapping.IsCtrl（Mac は ⌘、それ以外は Ctrl を見る）

| OS | ⌘（Meta） | Ctrl | 結果 | テスト |
|---|---|---|---|---|
| macOS | 真 | 真 | 真 | `MacではコマンドキーをCtrlとして扱う` |
| macOS | 真 | 偽 | 真 | 同上 |
| macOS | 偽 | 真 | 偽 | 同上 |
| macOS | 偽 | 偽 | 偽 | 同上 |
| Windows | 真 | 真 | 真 | 同上 |
| Windows | 真 | 偽 | 偽 | 同上 |
| Windows | 偽 | 真 | 真 | 同上 |
| Windows | 偽 | 偽 | 偽 | 同上 |

### 6.3 MessageWindow.ShowAsync（`owner is not null && owner.IsVisible` のときだけ親の上にモーダルで出す）

| 親がある | 親が見えている | 出し方 | テスト |
|---|---|---|---|
| 偽 | ― | 単独のウィンドウ | `親がないときと隠れているときは単独のウィンドウで出す` |
| 真 | 偽 | 単独のウィンドウ | 同上 |
| 真 | 真 | 親の上にモーダル | `確認ははいでtrue`・`確認はいいえとEscでfalse` |

### 6.4 FileDialogFilter.DefaultExtension（`"*." で始まる && 長さ > 2 && 3文字目以降に * がない`）

| 絞り込み | "*." で始まる | 長さ > 2 | 後ろに * がない | 結果 |
|---|---|---|---|---|
| （なし） | ― | ― | ― | null |
| `abc.wav` | 偽 | ― | ― | null |
| `*` | 偽 | ― | ― | null |
| `*.` | 真 | 偽 | ― | null |
| `*.*` | 真 | 真 | 偽 | null |
| `*.w*v` | 真 | 真 | 偽 | null |
| `*.wav` | 真 | 真 | 真 | `wav` |

テストは `保存のときの拡張子`。

### 6.5 WaveformView のシーク（`ratio is double && SeekCommand?.CanExecute(r) == true`）

| 位置を求められる（幅あり） | 命令がある | 実行できる | シーク | テスト |
|---|---|---|---|---|
| 偽 | ― | ― | しない | `波形の幅がなくなったらシークしない` |
| 真 | 偽 | ― | しない | `波形は右ボタン_実行できない命令_命令なしではシークしない` |
| 真 | 真 | 偽 | しない | 同上 |
| 真 | 真 | 真 | する | `波形を押してなぞるとシークする` |

### 6.6 その他の複合条件

| 場所 | 条件 | 通した組み合わせ |
|---|---|---|
| `SpectrumView.BarRects` | `values is null \|\| 長さ 0 \|\| 幅 <= 0` | null／空／幅 0／すべて偽（`スペクトラムの棒がないとき`・`スペクトラムの棒は範囲に収めすき間を空ける`） |
| `WaveformView` の描画 | `peaks.Length > 0 && 幅 > 0` | 波形なし／波形あり・幅あり（`波形を描ける`）。幅 0 の場合は描画自体が呼ばれない |
| `PianoKeyboardView.HitTestNote` | 黒鍵か && 黒鍵の範囲内 → 白鍵か && 白鍵の範囲内 | 黒鍵の上／黒鍵の下の白鍵／鍵盤の外（`黒鍵を先に調べ鍵盤の外はマイナス1`） |
| `PianoKeyboardView` の描画 | `押されている \|\| マウスの鍵盤` | 押されている・マウス・どちらでもない（`押された鍵盤とマウスの鍵盤を描ける`） |
| `SectionPager` の名前 | `Title が空 && 見出し付きの部品` | Title あり／見出し付き／どちらもない（番号）（`名前はTitle_見出し_番号の順に使う`） |
| `SectionPager` の切替ボタン | `更新中でない && 押されたボタン` | 更新中・押されていない・押された（`収まらないときはページに分けボタンで切り替える`） |
| `SectionPager` の最初のセクション | `ページ番号 < ページ数 && そのページが空でない` | ページあり／セクションなし（`セクションがないときも動く`） |
