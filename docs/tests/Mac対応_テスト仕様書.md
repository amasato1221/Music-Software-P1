# Mac対応（段階2：OS ごとの部品／段階3：画面の共通部品） テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | Mac対応設計書（DOC-07）の段階2。`MusicSoftware.Core/Platform`（`OsInfo`・`AppPaths`・`IDesktopShell`）、`MusicSoftware.Audio/Platform`（`IAudioFileReaders`・`BasicAudioFileReaders`・`AudioFileStreams`・`IMp3FileEncoder`・`PlatformServices`）、`ModeContext` の追加項目、各モードの `Platform*` 部品、`MusicSoftware.Platform.Windows`、`MusicSoftware.Platform.Mac` |
| 版数 | 1.5（7.8 節 段階3 PR 5c を追加。7.7 節 段階3 PR 5b は 1.4。7章 段階3 PR 5a は 1.3。9章 段階3 PR 4 は 1.2、6章 段階3 PR 1a は 1.1） |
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

## 7. 段階3 PR 5a：シーケンサーの画面（基本画面、`MusicSoftware.Sequencer.Avalonia`）

| 項目 | 内容 |
|---|---|
| 対象 | `src/Modes/Sequencer/MusicSoftware.Sequencer.Avalonia`（シーケンサー画面の本体：上の帯・表示の切り替え・コードとキー・コードトラックと自動伴奏・トラック一覧・全画面、ピアノロール、コードトラックの帯、ステップ入力、トラック設定、モードの作成） |
| 範囲外（次の PR） | 5b：ミキサー・オートメーション・音声トラックの波形。5c：楽譜・TAB譜（印刷は PDF に書き出す）・書き出しダイアログ（Mac は MP3 なし）・マスタリング試聴。それまでは画面に「Mac 版では準備中です」と出し、書き出しボタンは押しても何もしない |
| Mac で外すもの | VST3 楽器の画面を開く「楽器」ボタン（トラック一覧）は置かない（Mac対応設計書 4 章） |
| 実施日 | 2026-12-09 |
| 実行環境 | .NET SDK 10.0.115（Linux）/ xUnit v2 / Avalonia.Headless 12.2.1（Skia で実際に描く）/ coverlet。環境変数 `AVALONIA_TELEMETRY_OPTOUT=1` |
| 実行コマンド | `dotnet test tests/MusicSoftware.Sequencer.Avalonia.Tests --collect:"XPlat Code Coverage"` |
| 偽物 | シーケンサーのロジックのテストの `Fakes.cs`（楽器・音の出口・ダイアログなど）と `tests/Shared/TestAudioFiles.cs` をリンクして使う |

### 7.1 結果の概要

| テストクラス | 件数 | 成功 | 失敗 |
|---|---:|---:|---:|
| `PianoRollLayoutTests`（欄の判定・ホイール・カーソル・縦線の間隔・小節番号の間隔・ループの帯・グリッド合わせ・色の番号） | 61 | 61 | 0 |
| `PianoRollControlTests`（全部の欄を描く・ルーラーで再生位置とループ範囲・鍵盤で音を出す・鉛筆と右ドラッグの消しゴム・強さの欄・つかみが外れたとき・カーソル・ホイール・Mac の ⌘・再生位置への追従） | 12 | 12 | 0 |
| `SmallControlTests`（コードトラックの帯を描きクリックで選ぶ・ノートの縮小表示） | 15 | 15 | 0 |
| `StepSequencerViewTests`（再生位置の線・「行を追加」のメニュー・行の操作・最後の1行は消せない知らせ） | 14 | 14 | 0 |
| `TrackSettingsWindowTests`（音色の選択肢・初めの値・OK／キャンセル） | 9 | 9 | 0 |
| `SequencerViewTests`（スクロールバーの範囲・表示の切り替え・全画面・音声トラックの欄・タイマー・トラック設定・モードの作成） | 10 | 10 | 0 |
| 合計 | 121 | 121 | 0 |

- 行（C0）・分岐（C1）は自作のコードすべてで 100%。カバレッジの表で 100% にならないのは、Avalonia が `.axaml` から自動で作る読み込み用のコード（分岐 50%）だけ。
- WPF 版（`MusicSoftware.Sequencer.Views`）とロジック（`MusicSoftware.Sequencer`）は変えていない。

### 7.2 ピアノロールの欄の判定（`PianoRollLayout.AreaAt`、ノートの欄の下端＝24＋ノートの欄の高さ）

| Y＜24 | X≥56 | 24≤Y＜下端 | Y≥下端 | 欄 | テスト（`欄を判定する`） |
|---|---|---|---|---|---|
| 真 | 真 | ― | ― | ルーラー | (100,10)・(56,0) |
| 真 | 偽 | ― | ― | なし（左上の角） | (10,10)・(-5,-5) |
| 偽 | 偽 | 真 | 偽 | 鍵盤 | (10,100)・(55,24) |
| 偽 | 偽 | 偽 | 真 | なし（「強さ」の文字） | (10,350) |
| 偽 | 真 | 偽 | 真 | 強さの欄 | (100,350)・(56,328) |
| 偽 | 真 | 真 | 偽 | ノートの欄 | (100,100)・(56,24) |

### 7.3 ホイールの操作（`PianoRollLayout.ClassifyWheel`）

| Ctrl（Mac は ⌘） | Shift | 横の量 | 縦の量 | 操作 |
|---|---|---|---|---|
| 真 | 真／偽 | 0 | ≠0 | 拡大・縮小 |
| 真 | 真／偽 | 0／≠0 | 0 | なし（Ctrl は横の動きを使わない） |
| 偽 | 真 | 0 | ≠0 | 横スクロール（縦の量） |
| 偽 | 真 | ≠0 | 0 | 横スクロール（横の量） |
| 偽 | 真 | 0 | 0 | なし |
| 偽 | 偽 | 横の大きさ＞縦の大きさ | ― | 横スクロール（Mac のトラックパッドの横スワイプ） |
| 偽 | 偽 | 横の大きさ≤縦の大きさ | ≠0 | 縦スクロール（3 段ずつ） |
| 偽 | 偽 | 0 | 0 | なし |

Mac では Ctrl＋ホイールは拡大せず縦スクロールになり、⌘＋ホイールで拡大することを `MacではCommandで拡大しCtrlでは拡大しない` で確かめた。

### 7.4 カーソルの形（`PianoRollLayout.CursorFor`）

| ノートの欄 | 消しゴム | ノートの上 | 端 | 形 |
|---|---|---|---|---|
| 偽 | ― | ― | ― | 矢印 |
| 真 | 真 | ― | ― | 十字 |
| 真 | 偽 | 真 | 真 | 左右の矢印 |
| 真 | 偽 | 真 | 偽 | 四方向の矢印 |
| 真 | 偽 | 偽 | ― | 鉛筆・コードは手、選択は矢印 |

### 7.5 その他の複合条件

| 場所 | 条件 | 通した組み合わせ |
|---|---|---|
| `PianoRollLayout.CanDraw` | `幅 > 56 && 高さ > 96` | 真真／偽真／真偽 |
| `PianoRollLayout.ShowsLoop` | `終わり > 始まり && (ルーラー \|\| 有効)` | 終わり＝始まり／終わり＜始まり／ルーラー／有効／どちらでもない |
| `PianoRollLayout.WheelAmount` | 横スクロールで `Shift && 縦≠0` | 真真（縦）／真偽（横）／偽（横）／横スクロール以外（縦） |
| `PianoRollLayout.LineStep` | グリッドが 5px 以上 → 拍が 5px 以上 → 小節 | グリッド／拍／小節（グリッド 0 は 1 とみなす） |
| `PianoRollControl` の音の描画 | 右端＜0 \|\| 左端＞幅 \|\| 下端＜0 \|\| 上端＞高さ（見えない音は描かない） | 左・右・上・下の外の音と見える音 |
| `PianoRollControl` の番号 | 段の高さ＜9 \|\| 見えない \|\| 文字が入りきらない | 低い段／外の音／短い音／入る音 |
| `PianoRollControl` のルーラー | 押したボタンが左 | 左（再生位置を移す）／右（何もしない） |
| `PianoRollControl` のルーラーを離す | `Shift` | Shift あり（ループ範囲）／なし（再生位置） |
| `ChordLaneControl.IsSelected` | `選択あり && 開始位置が同じ` | 選択なし／違う位置／同じ位置 |
| `ChordLaneControl.IsInView` | `右端 >= 0 && 左端 <= 幅` | 偽真／境目（右端 0）／境目（左端＝幅）／真偽 |
| `ChordLaneControl` のクリック | `ViewModel あり && 左ボタン && X ≥ 56` | ViewModel なし／右ボタン／鍵盤の幅の中／すべて真 |
| `MiniNotesControl.NoteRects` | `ノートなし \|\| 幅 ≤ 0 \|\| 高さ ≤ 4` | null／空／幅 0／高さ 4／すべて偽 |
| `StepSequencerView.PlayheadX` | `再生中 && 見えている && 始まり ≤ 位置 < 終わり && ステップの欄の幅 > 0` | 各条件を 1 つずつ偽にした 5 通り＋すべて真（境目の 0 を含む） |
| `StepRowMenu.Build` | 取り込んだ音・サンプラーのキットがあるか | どちらもない（選べない）／どちらもある（選べる、パッド 1～16） |
| `TrackSettingsWindow.InitialPreset` | `指定あり && 選択肢にある` | 真真／指定あり・ない音色／指定なし |
| `TrackSettingsWindow.ToPreset` | `文字 && 既定でない` | 音色名／「（既定）」／null／文字でない |
| `SequencerView.OnTick` | 再生中か → 直前まで再生していたか | 再生中／止まっている／自分で止まった直後 |
| `SequencerView.ApplyFullScreen` | 今と同じ状態か → 全画面にするか | 同じ（何もしない）／全画面にする／戻す（幅を戻す） |
| `SequencerModeViewFactory.CreateView` | ViewModel の種類 | シーケンサー／準備中／それ以外（例外） |

### 7.6 手動テスト（Mac 実機、外枠 PR 1b のあとで実施）

| No | 内容 | 期待 | 結果 |
|---|---|---|---|
| MS-01 | シーケンサーを開き、鉛筆でノートを置く・動かす・長さを変える・右ドラッグで消す | Windows 版と同じに動く | 未実施 |
| MS-02 | ⌘＋ホイール・Shift＋ホイール・トラックパッドの横スワイプ | 拡大・横スクロールになる | 未実施 |
| MS-03 | ルーラーを押す・Shift＋ドラッグ | 再生位置が移る・ループ範囲が決まる | 未実施 |
| MS-04 | 再生・停止、メトロノーム、PC キーボードと MIDI キーボードで録音 | 音が出て録音できる | 未実施 |
| MS-05 | ステップ入力で内蔵ドラムの行を追加してマス目を押す | 鳴る、再生位置の線が動く | 未実施 |
| MS-06 | コード進行からコードトラックを作り、伴奏を作る | 帯にコードが並び、伴奏トラックができる | 未実施 |
| MS-07 | 全画面（F11）と戻す | 上の帯とトラック一覧が隠れ、戻すと元の幅に戻る | 未実施 |
| MS-08 | トラック一覧のダブルクリック | トラック設定が開き、名前・音色を変えられる | 未実施 |
| MS-09 | .msproj を保存して Windows 版で開く（とその逆） | 同じ内容で開ける | 未実施 |

### 7.7 段階3 PR 5b：ミキサー・オートメーション・音声トラックの波形

| 項目 | 内容 |
|---|---|
| 対象 | `MixerView`（ミキサーの帯・ページ切り替え・エフェクトのつまみ・マスタリング試聴の行）、`MixerStripColors`（帯の色）、`MixerInsertMenu`（「＋エフェクト」のメニュー）、`AutomationLanesControl`（オートメーションのレーン）、`AudioClipLaneControl`（音声トラックの波形の欄）、シーケンサー画面のオートメーションの行 |
| 範囲外（次の PR） | 5c：楽譜・TAB譜（印刷は PDF に書き出す）・書き出しダイアログ（Mac は MP3 なし） |
| Mac で外すもの | ミキサーの VST3（「＋エフェクト」のメニューの「VST3」欄、「プラグインの画面」ボタン）。Avalonia 版では出さない（Windows での扱いは段階5で決める） |
| WPF 版との違い | ミキサーの帯の欄は、高さが足りないときだけ縦にスクロールする（WPF 版は高さが足りないとフェーダーがミュート・ソロのボタンに重なる）。横スクロールは使わない |
| 実施日 | 2026-12-09 |
| 実行環境・コマンド | 7章の表と同じ |

#### 7.7.1 結果の概要

| テストクラス | 件数 | 成功 | 失敗 |
|---|---:|---:|---:|
| `AutomationLanesControlTests`（値と高さの変換・位置にあるレーン・点がないときの値・点の印・高さ・描画・クリックとドラッグと右クリック・ドラッグ中の右ボタン・つかみが外れたとき） | 11 | 11 | 0 |
| `AudioClipLaneControlTests`（ホイールの分類と量・線の間隔・秒・クリップ名・描画・ルーラーで再生位置・クリップのドラッグ・つかみが外れたとき・ホイールと Mac の ⌘） | 8 | 8 | 0 |
| `MixerViewTests`（帯の色・エフェクトのメニュー・幅に入る帯の数・ページ・部品と値のつながり・つまみの欄・マスタリング試聴の行のありなし） | 8 | 8 | 0 |
| `SequencerViewTests`（追加分：オートメーションの行でレーンを加え消す・ミキサーへの受け渡し） | 1 | 1 | 0 |
| 合計（5a の 121 件を含むテストプロジェクト全体） | 149 | 149 | 0 |

- 行（C0）・分岐（C1）は自作のコードすべてで 100%（7章と同じく、`.axaml` から自動で作るコードを除く）。
- WPF 版とロジックは変えていない。

#### 7.7.2 複合条件

| 場所 | 条件 | 通した組み合わせ |
|---|---|---|
| `AutomationLanesControl.LaneIndexAt` | `X < 56 \|\| Y < 0`、次に `番号 < レーンの数` | X が真／X 偽・Y 真／両方偽でレーンの中／両方偽でレーンより下 |
| `AutomationLanesControl.KnobValue` | パラメーター（音量・パン・それ以外）× トラックあり／なし | 音量あり／音量なし／パンあり／パンなし／それ以外 |
| `AutomationLanesControl.ShowsPointMarks` | `見えている点の数 ≤ 幅 ÷ 4` | 境目（真）／1 つ多い（偽） |
| `AutomationLanesControl` の高さ | `ViewModel あり && パネルを出している` | なし／あり・出していない／あり・出している（レーン 2 本・1 本） |
| `AutomationLanesControl.Press` | `ViewModel あり && レーンに当たった`、右ボタン → ドラッグ中か、左ボタン | ViewModel なし／レーンの外／右・ドラッグ中でない（消す）／右・ドラッグ中（何もしない）／左（ドラッグを始める）／中ボタン（何もしない） |
| `AutomationLanesControl` の離す | 離したボタンが左 | 左（編集を終える）／右（終えない） |
| `AutomationLanesControl` の動かす | `ドラッグ中 && ViewModel あり` | ドラッグ中でない／ドラッグ中・ViewModel なし／両方真 |
| `AutomationLanesControl` の再生位置の線 | `0 ≤ x && x ≤ 幅` | 左の外／中／右の外 |
| `AudioClipLaneControl.ClassifyWheel` | Ctrl（Mac は ⌘）なら `縦≠0`、それ以外は `横≠0 \|\| 縦≠0` | Ctrl・縦あり（拡大）／Ctrl・縦なし（なし）／横だけ・縦だけ（横スクロール）／両方 0（なし） |
| `AudioClipLaneControl` の描画 | `ViewModel あり && 幅 > 56 && 高さ > 24` | ViewModel なし／幅が足りない／高さが足りない／すべて真 |
| `AudioClipLaneControl` のクリップ | 音声トラックを選んでいるか → 見える範囲か → ファイルを読めたか → 選んでいるか、波形の 1 ピクセルの `ピーク ≤ 0` | 音声でないトラック／見える範囲の外／読めないファイル／選んだクリップ／無音の部分 |
| `AudioClipLaneControl` の押す | `ViewModel あり && 左ボタン`、X ≥ 56、ルーラーか | ViewModel なし／右ボタン／左の欄／ルーラー（再生位置）／クリップ（ドラッグ）／何もないところ（選択を外す） |
| `AudioClipLaneControl` のカーソル | `ルーラーより下 && クリップの上` | クリップの上（移動）／何もないところ／ルーラー |
| `AudioClipLaneControl` のドラッグの終わり | `ViewModel あり && クリップをドラッグ中`、離した／つかみが外れた | 離した（確定）／つかみが外れた（取り消し）／ViewModel が外れた（何もしない） |
| `MixerStripColors` | 帯なし・バス・マスター・トラック | 4 通りすべて（地の色・名前の帯・文字の色） |
| `MixerInsertMenu.Build` | エフェクトの種類があるか | ある（選ぶと加わる）／ない（選べない項目 1 つ） |
| `MixerView.ApplyStripsWidth` | `ViewModel あり && 幅 > 0` | ViewModel なし／幅 0／両方真（狭い＝ページあり、広い＝ページなし） |
| `MixerView.OnAddInsertClick` | 押した部品が帯のボタンか、ViewModel があるか | 帯でない部品／null／ViewModel なし／両方真 |
| マスタリング試聴の行 | `HasMasteringPreview` | あり（出す、キャラクターを選べる）／なし（隠す） |

#### 7.7.3 手動テスト（Mac 実機、外枠 PR 1b のあとで実施）

| No | 内容 | 期待 | 結果 |
|---|---|---|---|
| MS-10 | ミキサーを開き、フェーダー・パン・ミュート・ソロ・グループ・送りを動かす | 音が変わり、トラック一覧の音量・パンと合う | 未実施 |
| MS-11 | 「＋バス」・バスの名前の変更・「バスを削除」、ウィンドウを狭くしてページを切り替える | Windows 版と同じに動く | 未実施 |
| MS-12 | 「＋エフェクト」でエフェクトを加え、名前を押してつまみを動かす・順番を変える・外す | 音が変わる。VST3 の欄は出ない | 未実施 |
| MS-13 | マスタリング試聴をオンにして再生し、キャラクター・かかり具合・目標を変える | 再生音に処理がかかり、オフで元に戻る | 未実施 |
| MS-14 | オートメーションのレーンを加え、クリック・ドラッグで線を描く・点を動かす・右クリックで消す | 再生で音量・パンが線のとおりに変わる | 未実施 |
| MS-15 | 「つまみを記録」をオンにして再生中に音量・パンを動かす | 止めたときにレーンに記録される | 未実施 |
| MS-16 | 「＋音声」で WAV／AIFF を取り込み、波形のクリップをドラッグで動かす・Delete で消す・⌘＋ホイールで拡大 | 波形が出て、動かした位置で鳴る | 未実施 |

### 7.8 段階3 PR 5c：楽譜・TAB譜（PDF に書き出す）と書き出しダイアログ

| 項目 | 内容 |
|---|---|
| 対象 | `ScoreRenderer`（五線譜・TAB譜・コードダイアグラムを描く）、`ScoreControl`（楽譜の欄）、`ScorePdfExporter`・`ScorePage`（PDF の書き出し）、`ExportWindow`（書き出しダイアログ D-08）、シーケンサー画面の楽譜の欄と「PDF に書き出す…」、モードの作成（ダイアログと OS の部品を画面に渡す） |
| WPF 版との違い | 「印刷」の代わりに「PDF に書き出す…」（A4 縦、各ページを 300dpi の画像にして SkiaSharp で PDF にまとめる。印刷は書き出した PDF を開いて行う）。書き出し後に「ファイルの場所を開きますか？」と聞く。文字は Windows 専用のフォント（Yu Gothic UI・Segoe UI）を使わず OS の標準のフォントで描く。楽譜の記号は WPF 版と同じ Bravura（同じファイルを参照） |
| Mac で外すもの | 書き出しダイアログの形式の MP3（MP3 に変換できない環境では選択肢に出さない。前回 MP3 を選んでいたときは最初の形式にする） |
| 使うライブラリ | 新しいライブラリはない。SkiaSharp は Avalonia が描画に使っているもの（`Avalonia.Skia` を参照に加えた） |
| 実施日 | 2026-12-09 |
| 実行環境・コマンド | 7章の表と同じ |

#### 7.8.1 結果の概要

| テストクラス | 件数 | 成功 | 失敗 |
|---|---:|---:|---:|
| `ScoreRendererTests`（記号の文字・調号・加線・2度のずらし・ダイアグラムの点・段の上下の線・五線＋TAB／五線だけ／TAB だけを描く・引数の確認） | 5 | 5 | 0 |
| `ScoreControlTests`（説明の文字・ViewModel なし・譜面を出さないトラック・幅と高さ・再生位置と段の範囲・押す離す動かす・Mac の ⌘） | 7 | 7 | 0 |
| `ScorePdfExporterTests`（題名と幅・譜面がないとき・ページ分け・PDF の中身） | 4 | 4 | 0 |
| `ExportWindowTests`（MP3 の有無・前回 MP3 だったとき・書き出す／キャンセル・範囲の切り替え） | 3 | 3 | 0 |
| `SequencerScoreViewTests`（段へのスクロール・ファイル名・楽譜の欄と再生位置・PDF の書き出しの流れ・書き出しダイアログの出し方・モードの作成） | 7 | 7 | 0 |
| 合計（テストプロジェクト全体） | 175 | 175 | 0 |

- 行（C0）・分岐（C1）は自作のコードすべてで 100%（`.axaml` から自動で作るコードを除く）。
- 書き出した PDF は A4（595×842pt）で、ページ数がページ分けと合うことを確かめた。画面と PDF の見た目は画像で確認した。
- WPF 版とロジックは変えていない。

#### 7.8.2 複合条件

| 場所 | 条件 | 通した組み合わせ |
|---|---|---|
| `ScoreRenderer.TopLineY` | 五線があるか → TAB があるか | 五線あり／TAB だけ／どちらもない（段の上端） |
| `ScoreRenderer.BottomLineY` | TAB があるか | あり（最後の弦）／なし（最後の五線の第1線） |
| `ScoreRenderer.FlagOf` | 長さ × 符幹の向き | 8分・16分・32分 × 上・下、旗のない長さ |
| `ScoreRenderer.ShiftsHead` | `前をずらしていない && すき間が 1` | 真真／偽真／真偽 |
| `ScoreRenderer.IsDotInGrid` | `0 < 行 < 5` | 0／0.5／4.5／5 |
| `ScoreRenderer` の音符 | 全休符の小節／休符（全・付点・ふつう）／音符（全音符は符幹なし、付点は線の上と間、タイは次の音あり・小節の最後、臨時記号 4 種、加線の上下、選択中） | すべての組み合わせを 1 つの譜面に入れて描いた |
| `ScoreRenderer` の TAB | 弦に割り当てられたか、選択中か | 割り当てあり（選択中・そうでない）／なし（「?」） |
| `ScoreRenderer` のダイアグラム | フレット（弾かない・開放・押さえる）、開放から始まるか、行が格子の中か | ×・○・点、ナットを太く、「5fr」、格子の外 |
| `ScoreRenderer` の再生位置 | 段の中の小節にあるか | ある（線を描く）／ない |
| `ScoreControl` の ViewModel | `SequencerViewModel`／`ScoreViewModel`／それ以外 | 3 通り |
| `ScoreControl` の配置 | ViewModel あり → 配置あり | ViewModel なし／配置なし（ドラム）／あり |
| `ScoreControl` の幅 | 幅が決まっていない | 無限（800）／決まっている |
| `ScoreControl` の押す | `ViewModel あり && 左ボタン`、Ctrl（Mac は ⌘） | ViewModel なし／右ボタン／左・Ctrl なし／左・Ctrl あり／Mac の ⌘ |
| `ScoreControl.Describe` | 音か（弦の位置があるか）→ ダイアグラムか | 音・位置あり／音・位置なし／ダイアグラム／どちらでもない |
| `ScorePdfExporter.CreatePages` | `配置あり && 段がある`、1ページ目か | 配置なし／段なし／ドラム（譜面なし）／複数ページ（題名は1ページ目だけ） |
| `SequencerView.ScoreScrollTarget` | `段あり && (上にはみ出す \|\| 下にはみ出す)` | 段なし／見えている／上にはみ出す／下にはみ出す |
| `SequencerView` の楽譜を追う | 再生中か → 楽譜を出しているか | 再生中・楽譜（追う）／再生中・ピアノロール（追わない）／止まった直後（再生位置を消す） |
| `SequencerView.ExportScorePdf` | ダイアログあり → 譜面あり → 保存先を選んだ → 書けた → 場所を開くか | ダイアログなし／譜面なし（ドラム）／選ばない／書けない（フォルダがない）／開かない／開く |
| `ExportWindow` の形式 | MP3 に変換できるか、前回の形式が選択肢にあるか | できる・MP3／できない・MP3（最初の形式にする）／できない・WAV 24bit（そのまま） |

#### 7.8.3 手動テスト（Mac 実機、外枠 PR 1b のあとで実施）

| No | 内容 | 期待 | 結果 |
|---|---|---|---|
| MS-17 | 表示を「楽譜」「TAB」「楽譜＋TAB」に切り替え、鉛筆で音を置く・選ぶ・⌘ で選択に足す | Windows 版と同じに動き、記号が正しく出る | 未実施 |
| MS-18 | 音部記号・表示の細かさ・チューニング・弦の変更・コードダイアグラムの挿入 | 譜面に反映される | 未実施 |
| MS-19 | 再生中の楽譜 | 再生位置の線が動き、見えない段へスクロールする | 未実施 |
| MS-20 | 「PDF に書き出す…」で保存し、場所を開いてプレビューで開き印刷する | A4 の PDF ができ、日本語の題名と記号が出て印刷できる | 未実施 |
| MS-21 | 「書き出し…」を開く | 形式に MP3 がない。WAV・AIFF で書き出せる（ミックス・ステム・マスタリング補助） | 未実施 |

## 9. 段階3 PR 4：録音・エフェクトとオーディオ編集の画面（`MusicSoftware.Recorder.Avalonia`・`MusicSoftware.AudioEdit.Avalonia`）

| 項目 | 内容 |
|---|---|
| 対象 | `src/Modes/Recorder/MusicSoftware.Recorder.Avalonia`（録音・エフェクト画面、テイク録音の画面、テイクのレーン `TakeLanesControl`、値の変換、モードの作成）、`src/Modes/AudioEdit/MusicSoftware.AudioEdit.Avalonia`（オーディオ編集画面、タイミングの波形 `TimingEditorView`、音程のページとピアノロール `PitchRollView`、モードの作成） |
| 実施日 | 2026-12-09 |
| 実行環境 | .NET SDK 10.0.115（Linux）/ xUnit v2 / Avalonia.Headless 12.2.1（Skia で実際に描く）/ coverlet。環境変数 `AVALONIA_TELEMETRY_OPTOUT=1` |
| 実行コマンド | `dotnet test tests/MusicSoftware.Recorder.Avalonia.Tests` と `dotnet test tests/MusicSoftware.AudioEdit.Avalonia.Tests`（カバレッジは `--collect:"XPlat Code Coverage" -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Format=json`。cobertura 形式は Avalonia の自動生成コードの名前に使えない文字があり coverlet が書き出せないため json で集計） |
| 設計 | Mac対応設計書 3.1・3.3。見た目と操作は WPF 版（`*.Views`）と同じ |

### 9.1 結果の概要

| テストクラス | 件数 | 成功 | 失敗 |
|---|---:|---:|---:|
| `RecorderViewTests`（変換、モードの作成3通り、通常録音／テイク録音の切り替え、VST3 が使えない（Mac）／使えるとき、MP3 変換のボタン、OFF のエフェクトとペダルボード、並べ替え・削除のボタン、録音一覧と処理中の覆い） | 17 | 17 | 0 |
| `TakeCompViewTests`（更新タイマーの動く条件、一覧のダブルクリック、レーンの計算・大きさ・ドラッグ・マウス操作・描画） | 14 | 14 | 0 |
| `AudioEditViewTests`（モードの作成、更新タイマー、ページの切り替え（タイミング／音程／準備中）、未保存の印、音程ページの上下キー） | 7 | 7 | 0 |
| `DrawingViewTests`（タイミング：説明の OS 表記・押す・動かす・ホイール・キー・マウス操作・描画、音程：ページなし・選んでドラッグ・マウス操作・描き直しの判定・折れ線） | 24 | 24 | 0 |
| 合計 | 62 | 62 | 0 |

- 行（C0）・分岐（C1）は自作のコード（`.cs`）すべてで 100%。100% にならないのは、Avalonia が `.axaml` から自動で作る読み込み用のコード（分岐 50%）だけ。
- `dotnet build MusicSoftware.slnx -c Release -warnaserror` で警告 0。WPF 版のファイル・ロジックは変えていない。

### 9.2 WPF 版との違い

| 場所 | WPF 版 | Avalonia 版 | 理由 |
|---|---|---|---|
| 録音一覧 | `ListView`＋`GridView`（列幅を合わせる） | `ListBox`＋見出しの行（ファイル名の列が残りの幅を使う） | Avalonia 標準に GridView がない（DataGrid は別パッケージのため増やさない） |
| VST3 の欄・「プラグイン画面」 | Windows で表示 | ロジックの `IsVst3Available`／`IsPlugin` で出し分け（Mac では出ない） | Mac は VST3 を外す（設計書 6章） |
| 「MP3 に変換」 | 使えるときだけ押せる | 同じ（Mac は MP3 書き出しを外したので押せない） | 段階2の決定 |
| タイミングの印を消すキー | Delete | Delete と Back（Mac の delete キー） | Mac のキーボードの「delete」は Back のため |
| 複数選択・移動の説明 | Ctrl+クリック・Shift+ホイール | Mac では ⌘クリック・⇧ホイールと書き、⌘ を Ctrl として扱う | 共通部品 `KeyMapping` の決まり |

### 9.3 複合条件の条件網羅・複数条件網羅

#### TakeLanesControl.BeginDrag（`テイクの行でない || 名前の欄`ならドラッグしない）

| テイクの行でない（take <= 0） | 名前の欄（x < 64） | 結果 | テスト |
|---|---|---|---|
| 真 | 真 | 始めない | `ドラッグ_始める条件` |
| 真 | 偽 | 始めない | 同上 |
| 偽 | 真 | 始めない | 同上 |
| 偽 | 偽 | 始める | 同上 |

#### TakeLanesControl.EndDrag（`AssignCommand?.CanExecute(request) == true` のときだけ送る）

| ドラッグ中 | 命令がある | 実行できる | 結果 | テスト |
|---|---|---|---|---|
| 偽 | ― | ― | false（何もしない） | `ドラッグ_区間を送る_送れないときは送らない` |
| 真 | 真 | 真 | 送る | 同上 |
| 真 | 真 | 偽 | 送らない | 同上 |
| 真 | 偽 | ― | 送らない | 同上 |

#### TakeCompView の更新タイマー（`画面に置かれている && 表示中` のときだけ動かす）

| 置かれている | 表示中 | タイマー | テスト |
|---|---|---|---|
| 偽 | 真 | 止まる | `画面_表示中で画面に置かれている間だけ更新する` |
| 偽 | 偽 | 止まる | 同上 |
| 真 | 偽 | 止まる | 同上 |
| 真 | 真 | 動く | 同上 |

#### TakeCompView のダブルクリック（`ViewModel がある && 開ける`）

| ViewModel がある | 開ける | 結果 | テスト |
|---|---|---|---|
| 偽 | ― | 何もしない | `画面_一覧のダブルクリック_開けるときだけ開く` |
| 真 | 偽 | 何もしない | 同上 |
| 真 | 真 | 開く | 同上 |

#### TimingEditorView の描画（`ページなし || 音なし || 幅 < 2 || 表示範囲が空` なら地だけ）

| ページなし | 音なし | 幅 < 2 | 結果 | テスト |
|---|---|---|---|---|
| 真 | ― | ― | 地だけ | `タイミング_ページや音がないときは何もしない` |
| 偽 | 真 | ― | 地だけ | 同上 |
| 偽 | 偽 | 真 | 地だけ | `タイミング_描画_グリッドの細かさが変わっても描ける` |
| 偽 | 偽 | 偽 | 波形・グリッド・印を描く | 同上 |

表示範囲が空になる（ViewEnd <= ViewStart）ことはロジックが許さないため、通常の操作では偽のみ（WPF 版と同じ守り）。

#### TimingEditorView.PressAt（ダブルクリック && 印がない → 足す、印がある → 選ぶ（Ctrl なしならドラッグ）、Ctrl なし → 選択を外す）

| ダブルクリック | 印の上 | Ctrl（Mac は ⌘） | 結果 | テスト |
|---|---|---|---|---|
| 真 | 偽 | 偽 | 印を足す | `タイミング_押す_印を選ぶ_ドラッグを始める_選択を外す_印を足す` |
| 真 | 真 | 偽 | 選んでドラッグ | 同上 |
| 偽 | 真 | 偽 | 選んでドラッグ | 同上 |
| 偽 | 真 | 真 | 足して選ぶ（ドラッグしない） | 同上 |
| 偽 | 偽 | 偽 | 選択を外す | 同上 |
| 偽 | 偽 | 真 | 何も変えない | 同上 |

#### TimingEditorView.MoveTo（`ドラッグ中 && ボタンを押している` なら印を動かす）

| ドラッグ中 | 押している | 印が動く | テスト |
|---|---|---|---|
| 偽 | 偽 | 動かない | `タイミング_動かす_ドラッグ中でボタンを押しているときだけ印が動く` |
| 真 | 偽 | 動かない | 同上 |
| 真 | 真 | 動く | 同上 |

#### TimingEditorView のグリッド（線の間隔 >= 4px なら細かい線、`拍の間隔 < 2px` なら描かない、`拍の上 && 4拍目 && 小節の幅 > 30px` なら小節の番号）

全体表示・拡大・3連符／1/32・幅 20px・幅 3px の描画で、すべての組み合わせを通した（`タイミング_描画_グリッドの細かさが変わっても描ける`）。

#### PitchRollView の行（`C の音 && 行の高さ >= 8px` なら音名）

| C の音 | 高さ >= 8 | 音名 | テスト |
|---|---|---|---|
| 真 | 真 | 出す | `音程_ページがないとき` |
| 真 | 偽 | 出さない | `イベント_ページや音がないときは何もしない` |
| 偽 | ― | 出さない | 両方 |

#### PitchRollView の描き直し（`CurveVersion || SelectedNote || Track` の変更）

各名前・それ以外・null を `音程_描き直しが必要な変更` で確認。

### 9.4 手動テスト（Mac 実機・Windows、外枠 PR 1b のあとに実施）

| No | 内容 | 期待 | 結果 |
|---|---|---|---|
| MM-30 | 録音・エフェクト：入力デバイスを選んで録音・一時停止・停止 | 録音一覧に増える。レベルメーターが動く | 未実施 |
| MM-31 | エフェクトを足す・並べ替え・OFF・つまみを動かしてモニター | OFF のつまみは薄く動かせない。モニターの音が変わる | 未実施 |
| MM-32 | ペダルボード・ギターアンプを足し、系統 A・B にペダルを足す | ペダルの並べ替え・取り外しができる | 未実施 |
| MM-33 | Mac で VST3 の欄が出ないこと、「MP3 に変換」が押せないこと | 出ない・押せない | 未実施 |
| MM-34 | テイク録音：ループ録音して、レーンをドラッグで選び、完成版を試聴・書き出し | 選んだ区間の色で完成版が変わり、録音一覧に追加される | 未実施 |
| MM-35 | オーディオ編集：WAV・M4A を開き、タイミングで印を動かして試聴・確定・WAV 保存 | 編集が音に反映される | 未実施 |
| MM-36 | タイミング：⌘クリックで複数選択、⇧ホイールで移動、delete キーで印を消す | Mac のキーで操作できる | 未実施 |
| MM-37 | 音程：音を上下にドラッグ・↑↓キー・寄せる・ビブラート | 半音ずつ動き、試聴で音程が変わる | 未実施 |
