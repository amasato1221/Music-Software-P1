# Mac 版で使えない機能の表示（Issue #124） テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | `MusicSoftware.Core.Platform.PlatformLimitNotice`、`MusicSoftware.Shared.Avalonia.Controls.UnavailableTip`、Mac 版（Avalonia）の録音・エフェクト画面、シーケンサーの書き出し画面（D-08）とミキサーの「＋エフェクト」メニュー、シンセ画面 |
| 版数 | 1.0 |
| 実施日 | 2026-12-11 |
| 実行環境 | .NET SDK 10.0.116（Linux）/ xUnit / Avalonia.Headless 12.2.1 / coverlet |
| 実行コマンド | `dotnet build MusicSoftware.slnx --no-incremental -warnaserror` の後、`dotnet test tests/MusicSoftware.<名前>.Tests --collect:"XPlat Code Coverage"`（Core・Shared.Avalonia・Recorder.Avalonia・Sequencer.Avalonia・Synth.Avalonia） |

## 1. 範囲

Mac 版では VST3 プラグインと MP3 の書き出し・変換が使えない。これまでは画面から項目が消えるだけで理由が分からなかったため、次のように変えた。Windows 版（WPF）は変えていない。

| 画面 | 変更前 | 変更後 |
|---|---|---|
| 録音・エフェクト：VST3 の欄 | 出さない | 灰色（押せない）で出し、「（Mac 版では使えません）」の注記と理由のツールチップ |
| 録音・エフェクト：「MP3 に変換」 | 押せない | 押せないまま、理由のツールチップ（押せない状態でも出す） |
| シーケンサー：書き出し | 形式から MP3 を外す | 外したうえで、形式の下に「MP3 は Mac 版では使えません。WAV か AIFF を選んでください。」 |
| シーケンサー：ミキサーの「＋エフェクト」 | 内蔵エフェクトだけ | 最後に区切り線と押せない「VST3 プラグイン（Mac 版では使えません）」 |
| シンセ：VST3 楽器 | 出さない | 灰色の欄（押せない選択欄と「使う」）と注記・理由のツールチップ |

Issue の改善案2（手引きに Windows と Mac の違いの表）は、手引きの Issue で扱う。

## 2. 網羅の基準

命令網羅（C0）・判定条件網羅（C1）・条件網羅（C2）・複数条件網羅（MCC）。今回の判定はすべて条件が1つなので、C1・C2・MCC は真・偽の2通りで満たす（使えるかの値が bool 以外のときは「使えない」とみなす分岐も通す）。

## 3. テストと結果

| テスト | 内容 | 期待 | 結果 |
|---|---|---|---|
| `PlatformLimitNoticeTests.使えないときだけ理由を返す` | 使える／使えない | null／理由 | 成功 |
| `PlatformLimitNoticeTests.理由がnullなら例外` | 理由が null | ArgumentNullException | 成功 |
| `PlatformLimitNoticeTests.説明文は理由と代わりの方法を含む` | 各文 | 「Mac 版」と代わりの方法（内蔵、WAV、AIFF）を含む | 成功 |
| `UnavailableTipTests.使えないときだけ理由を返す` | true／false／null／文字列 | null／理由／理由／理由 | 成功 |
| `UnavailableTipTests.用意したコンバーターは各機能の理由を返す` | VST3・MP3 変換 | それぞれの理由 | 成功 |
| `UnavailableTipTests.理由がnullなら例外` | 理由が null | ArgumentNullException | 成功 |
| `RecorderViewTests.画面_VST3が使えないとき_欄を灰色で出し理由を添える` | VST3 なし | 欄は見えて押せない、ツールチップ（押せなくても出す）、注記あり | 成功 |
| `RecorderViewTests.画面_VST3が使えるとき_欄とプラグイン画面のボタンを出す` | VST3 あり | 欄は押せる、ツールチップなし、注記なし | 成功 |
| `RecorderViewTests.画面_MP3に変換のボタン_使えるときだけ押せる`（2通り） | MP3 あり／なし | 押せる・ツールチップなし／押せない・理由のツールチップ | 成功 |
| `ExportWindowTests.前回MP3でも変換できなければ最初の形式にする` | MP3 なし／あり | 注記を出す（文言は Mp3Export）／出さない | 成功 |
| `MixerViewTests.エフェクトのメニューは種類を並べ選ぶと加える` | VST3 なし（エフェクトあり・なし） | 最後に区切り線と押せない VST3 の項目 | 成功 |
| `MixerViewTests.エフェクトのメニュー_VST3が使えるときは理由の項目を出さない` | VST3 あり | 区切り線も VST3 の項目もない | 成功 |
| `MixerViewTests.エフェクトを加えてつまみを出し閉じる` | 実際のメニュー | 種類＋2件、最後は押せない VST3 の項目 | 成功 |
| `SynthViewTests.SA06`・`SA24`（3通り） | Plugin なし／使えない／使える | 灰色の欄を出す／出す／出さない。選択欄・ボタンは押せない | 成功 |

結果の件数（テストプロジェクト全体）: Core 1178、Shared.Avalonia 130、Recorder.Avalonia 31、Sequencer.Avalonia 180、Synth.Avalonia 33。すべて成功、失敗 0。

## 4. 判定の網羅

| 場所 | 判定 | 通した値 |
|---|---|---|
| `PlatformLimitNotice.ReasonIfUnavailable` | `isAvailable` | 真・偽 |
| `UnavailableTip.For` の変換 | `v is true` | true（真）、false・null・文字列（偽） |
| `ExportWindow` の注記 | `!mp3Available` | 真・偽 |
| `MixerInsertMenu.Build` | `!mixer.IsVst3Available` | 真・偽（`entries.Count == 0` の真・偽と組み合わせ：エフェクトあり×VST3 なし、なし×なし、あり×あり） |
| 録音の VST3 欄の `IsEnabled`・注記の `IsVisible` | `IsVst3Available` | 真・偽 |
| シンセの灰色の欄の `IsVisible` | `!ShowPlugin` | 真（Plugin なし・使えない）・偽（使える） |

カバレッジ：`PlatformLimitNotice`・`UnavailableTip`・`MixerInsertMenu`・`ExportWindow`（コードビハインド）は行・分岐とも 100%。

## 5. 手動テスト（Mac 実機）

| No | 操作 | 期待 | 結果 |
|---|---|---|---|
| M-01 | 録音・エフェクトでエフェクトチェーンを見る | VST3 の欄が灰色、「（Mac 版では使えません）」が出る。欄に乗せると理由のツールチップ | 未実施 |
| M-02 | 録音一覧の「MP3 に変換」に乗せる | 押せない状態のまま理由のツールチップが出る | 未実施 |
| M-03 | シーケンサーの書き出しを開く | 形式に MP3 がなく、形式の下に理由と WAV／AIFF の案内 | 未実施 |
| M-04 | ミキサーの「＋エフェクト」を押す | 最後に押せない「VST3 プラグイン（Mac 版では使えません）」 | 未実施 |
| M-05 | シンセ画面の上段を見る | VST3 楽器の灰色の欄と注記。乗せると理由のツールチップ | 未実施 |
