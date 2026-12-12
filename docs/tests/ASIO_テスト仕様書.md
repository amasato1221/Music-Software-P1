# ASIO 出力・入力 テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | Issue #118 の改善案 2（ASIO）。`MusicSoftware.Core/Settings/AudioOutputMode.cs`（`AudioOutputMode.Asio`・`AudioOutputModeChoice.Available`・`AudioLatencyText` の方式名とお知らせ）、`AppSettings.AsioDriverName`、`SettingsViewModel`（ASIO ドライバーの選択・ドライバーの設定ボタン・変更判定）、`MusicSoftware.Audio/Platform/AsioRouting.cs`（入力の選択肢・ID の読み取り・並べ替え）、`IAudioOutput.ActiveMode`・`IAudioOutputDevice` の ASIO 用の既定の実装、Windows の `AsioEngine`・`WasapiAudioOutput`・`WasapiAudioInput`・`WindowsPlatform` |
| 版数 | 1.0 |
| 実施日 | 2026-12-12 |
| 実行環境 | .NET SDK 10.0.116（Linux 上で実行。ASIO を開く部分（`MusicSoftware.Platform.Windows`）と設定画面はビルドのみで、実機の確認は 4 章の手動テスト） / xUnit / coverlet |
| 実行コマンド | `dotnet test tests/MusicSoftware.Core.Tests --collect:"XPlat Code Coverage"`、`dotnet test tests/MusicSoftware.Audio.Tests --collect:"XPlat Code Coverage"` |
| 使う部品 | NAudio.Asio 3.3.0（MIT ライセンス。NAudio と同じ版） |
| 前提 | 排他モード・遅れの自動補正は `docs/tests/低遅延と遅れ補正_テスト仕様書.md`（PR #154） |

## 1. 網羅の基準

| 基準 | 意味 | 確認の方法 |
|---|---|---|
| 命令網羅（C0） | すべての文を一度は実行する | coverlet の行カバレッジが対象ファイルで 100% |
| 判定条件網羅（C1） | すべての分岐で真と偽の両方を通る | coverlet の分岐カバレッジが対象ファイルで 100% |
| 条件網羅（C2） | 複合条件の中の個々の条件が真と偽の両方になる | 3 章の表の組み合わせをテストで実行 |
| 複数条件網羅（MCC） | 複合条件の中の条件の真偽の組み合わせをすべて通す | 3 章の表（短絡評価で実行されない組み合わせは「―」） |

## 2. 結果の概要

| テスト | 件数（追加・変更） | 成功 | 失敗 |
|---|---:|---:|---:|
| Core `AudioLatencyTextTests`（3 つの方式・ASIO の有無で変わる選択肢・遅れの表示・お知らせ） | 20 | 20 | 0 |
| Core `SettingsViewModelTests`（ASIO ドライバーの選択・変更判定・ドライバーの設定ボタン） | 12 | 12 | 0 |
| Audio `AsioRoutingTests`（入力の選択肢・ID の読み取り・左右に分ける・並べる・ミリ秒） | 21 | 21 | 0 |
| Audio `PlatformTests`（ASIO 用の既定の実装・今の方式） | 3 | 3 | 0 |

- `AudioOutputMode.cs`・`SettingsViewModel.cs`・`AppSettings.cs`・`AsioRouting.cs`・`IAudioOutput.cs`・`PlatformServices.cs` の行（C0）・分岐（C1）はいずれも 100%。
- 全体（Linux で実行できるもの）：Core 1,714件・Audio 603件・Player 1,238件・Sequencer 1,634件・Recorder 656件ほか、すべて成功。`dotnet build MusicSoftware.slnx --no-incremental -warnaserror` で警告 0。
- 既存テストの変更：`AudioLatencyText.Describe`・`FallbackMessage` の引数を、排他かどうか（bool）から方式（`AudioOutputMode`）に変えたため、`AudioLatencyTextTests` を書き直した。`SettingsViewModelTests` の「出力の方式の選択肢」は、ASIO ドライバーがないとき 2 つになることを確かめる形に変えた。

## 3. 複合条件の条件網羅・複数条件網羅

### 3.1 AudioLatencyText.FallbackMessage（選んだ方式で開けなかったお知らせ）

`requested == Shared || requested == active` が真なら null。偽ならお知らせを返し、文面は `requested == Asio` で分ける。

| No | 標準を選んだ | 選んだ方式で開けた | ASIO を選んだ | 結果 |
|---|---|---|---|---|
| 1 | 真 | ―（標準で開けた） | ― | null |
| 2 | 真 | ―（排他で開いていても） | ― | null |
| 3 | 偽 | 真（排他） | ― | null |
| 4 | 偽 | 真（ASIO） | ― | null |
| 5 | 偽 | 偽 | 偽 | 排他モードの文面 |
| 6 | 偽 | 偽 | 真 | ASIO の文面 |

### 3.2 SettingsViewModel.AudioChanged（出力を開き直すか）

`デバイスが変わった || バッファが変わった || 方式が変わった || (ASIO を選んでいる && ドライバーが変わった)`。前の 3 項の 8 通りは PR #154 のテストのまま。最後の項は前の 3 項をすべて偽にして確かめる。

| No | ASIO を選んでいる | ドライバーが変わった | 結果 |
|---|---|---|---|
| 1 | 真 | 真 | 真（開き直す） |
| 2 | 真 | 偽 | 偽 |
| 3 | 偽 | ―（変えた） | 偽 |
| 4 | 偽 | ―（変えない） | 偽 |

### 3.3 ShowAsioControlPanelCommand.CanExecute（ドライバーの設定ボタン）

`AsioControlPanel is not null && SelectedAsioDriver is not null`

| No | 開く処理がある | ドライバーを選んでいる | 結果 |
|---|---|---|---|
| 1 | 真 | 真 | 押せる（押すと選んだドライバーの画面を開く） |
| 2 | 真 | 偽 | 押せない |
| 3 | 偽 | ― | 押せない |
| 4 | 偽 | ― | 押せない |

### 3.4 AsioRouting.ParseInput（録音の入力 ID を読む）

| No | 条件 | 結果 |
|---|---|---|
| 1 | null、または `asio-in:` で始まらない（WASAPI の ID） | 既定（1+2、1 チャンネルの装置なら 1） |
| 2 | `+` で 3 つ以上に分かれる、または 1 つ目が数字でない | 既定 |
| 3 | 2 つ目が数字でない、または隣り合っていない | 既定 |
| 4 | 先頭が負、または最後のチャンネルが装置の数を超える | 既定 |
| 5 | 正しいモノラル（`asio-in:3`）・ステレオ（`asio-in:2+3`） | そのチャンネル |

### 3.5 Windows の ASIO（ビルドのみ。4 章の手動テストで確認）

| 判定 | 真のとき | 偽のとき | 手動テスト |
|---|---|---|---|
| 方式が ASIO で、ドライバーを開けた | ASIO で鳴らす（`ActiveMode = Asio`） | 共有モードで開いて知らせる | A-02・A-05 |
| ドライバーが 48kHz に対応 | 開く | 例外 → 共有モード | A-05 |
| 出力チャンネルが 2 以上 | 左右に出す | 1 チャンネル目に左だけ出す | ― |
| 出力が ASIO のとき録音を始める | 同じ装置の入力チャンネルから受け取る | WASAPI の入力デバイス（ASIO の ID が残っていれば既定のデバイス） | A-03・A-07 |
| ASIO が止まった（装置が外れた） | 共有モードの既定のデバイスで開き直し、録音には停止を知らせる | ― | A-08 |

## 4. 手動テスト（Windows で実施）

ASIO 対応のオーディオインターフェースがない場合は、無料の ASIO4ALL（https://asio4all.org/）を入れると A-01〜A-07 を確かめられる。

| No | 手順 | 期待する結果 | 結果 |
|---|---|---|---|
| A-01 | ASIO ドライバーを入れていない PC で設定を開く | 「出力の方式」に ASIO が出ない | 未実施 |
| A-02 | ASIO4ALL を入れて設定を開き、方式を「ASIO（オーディオインターフェース）」にする | 「ASIO ドライバー」の欄と説明が出る。ドライバーを選んで OK するとステータスバーの出力が「ASIO: ASIO4ALL v2」になり、プレイヤーの音が出る | 未実施 |
| A-03 | ASIO のまま、録音・エフェクトを開いて入力の一覧を見る | 「ASIO 入力 1+2（ステレオ）」「ASIO 入力 1：…」などが並ぶ。選んで録音すると録れる | 未実施 |
| A-04 | 設定の「ドライバーの設定…」を押す | ドライバーのメーカーの設定画面が開く | 未実施 |
| A-05 | 48kHz に対応しない設定にする、またはほかのアプリで ASIO を使った状態で ASIO を選ぶ | 「ASIO で開けなかったため、標準（共有モード）で鳴らしています…」が出て、音は共有モードで鳴る | 未実施 |
| A-06 | ASIO で鳴らしているときに設定を開く（録音・モニター中も） | 今の遅れが「出力 ○ms ＋ 入力 ○ms ＝ 合計 ○ms（ASIO）」になる | 未実施 |
| A-07 | 方式を標準に戻して録音を始める | WASAPI の入力デバイスで録音できる（ASIO の入力を選んでいた場合は既定のデバイス） | 未実施 |
| A-08 | ASIO 対応の USB 機器で、鳴らしている途中に USB を抜く | 録音中なら止まり、出力は共有モードの既定のデバイスで鳴り直す | 未実施 |
| A-09 | ASIO 対応機器でギターをつなぎ、ギターアンプを通してモニターする | 排他モードより遅れが小さく感じられる | 未実施 |

## 5. 設計からの補足

- ASIO は入力と出力を同じ装置で扱う決まりがある。そのため `AsioEngine` を出力と録音の入力で 1 つ共有し、デュプレックス（`AsioDevice.InitDuplex`）で開く。入力は最大 16 チャンネルを開き、録音で選んだ 1 チャンネルまたは隣り合う 2 チャンネルだけを渡す。
- ミキサーは 48kHz・ステレオで、ASIO も 48kHz で開く。サンプリング周波数を変える処理は遅れが増えるので入れていない。
- 遅れはドライバーの報告値（`OutputLatencySamples`・`InputLatencySamples`）を使い、テイク録音の自動補正にもこの値が入る。
- ASIO ではバッファの大きさをドライバーの設定画面で決めるため、設定の「バッファ」と「出力デバイス」は使わない。
