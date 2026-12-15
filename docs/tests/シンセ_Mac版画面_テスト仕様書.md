# シンセサイザー Mac版の画面（Avalonia 版） テスト仕様書・結果

| 項目 | 内容 |
|---|---|
| 対象 | `src/Modes/Synth/MusicSoftware.Synth.Avalonia`（`SynthModeViewFactory`・`SynthView`・`PresetNameWindow`・`ScopeView`）。Mac対応 段階3 PR 3 |
| 版数 | 1.2（2026-12-11 Issue #124 で SA24 を追加、SA06 を変更。2026-12-15 Issue #187 で SA25 を追加、SA06・SA10 を変更） |
| 実施日 | 2026-12-09 |
| 実行環境 | .NET SDK 10.0.115（Linux）/ xUnit v2 / Avalonia.Headless 12.2.1（Skia で実際に描く）/ coverlet。環境変数 `AVALONIA_TELEMETRY_OPTOUT=1` |
| 実行コマンド | `dotnet test tests/MusicSoftware.Synth.Avalonia.Tests --collect:"XPlat Code Coverage"` |
| 設計 | Mac対応設計書 3.1・4章・7章、画面遷移図 M-02・D-03。ロジック（`SynthViewModel`）は WPF 版と共通で、そのテストはシンセ_テスト仕様書 |

## 1. 範囲と WPF 版との違い

- WPF 版（`MusicSoftware.Synth.Views`）と同じ並び・同じ操作の画面を Avalonia で作った。WPF 版のファイルと ViewModel は変えていない。
- VST3 楽器の欄（プラグインの選択・画面・内蔵に戻す）は使えない（Mac では VST3 を使えないため。Mac対応設計書 4章。Windows での扱いは段階5で決める）。代わりに、押せない灰色の欄と「（Mac 版では使えません）」の注記・理由のツールチップを出す（Issue #124、Mac版の使えない機能_テスト仕様書）。
- プリセット名の入力画面（D-03）は、Avalonia の非同期のダイアログを `ModalRunner` で閉じるまで待つ形にした（ViewModel の `PresetNamePrompt` が同期のため）。
- オシロスコープの更新（約30回／秒）は、画面に出ている間だけ動く（WPF 版の Loaded／Unloaded の代わりに、画面への追加／取り外しで開始・停止）。

## 2. 網羅の基準

| 基準 | 意味 | 確認の方法 |
|---|---|---|
| 命令網羅（C0） | すべての文を一度は実行する | coverlet の行カバレッジ 100% |
| 判定条件網羅（C1） | すべての分岐で真と偽の両方を通る | coverlet の分岐カバレッジ。自作のコードは 100% |
| 条件網羅（C2） | 複合条件の中の個々の条件が真と偽の両方になる | 4章の表の組み合わせをテストで実行 |
| 複数条件網羅（MCC） | 複合条件の中の条件の真偽の組み合わせをすべて通す | 4章の表（短絡評価で実行されない組み合わせは「―」） |

カバレッジの表で 100% にならないのは、Avalonia が `SynthView.axaml` から自動で作る読み込み用のコード（`InitializeComponent` の中、分岐 50%）だけ。

## 3. 結果の概要

| テストクラス | No | 件数 | 成功 | 失敗 |
|---|---|---:|---:|---:|
| `SynthViewTests`（モードの作成、画面の表示、ボタン・つまみ・選択欄・鍵盤と ViewModel のつながり、オシロスコープ、保存の流れ、ユニゾン・エフェクト） | SA01〜SA14、SA24、SA25 | 18 | 18 | 0 |
| `PresetNameWindowTests`（初めの名前・全選択、親の有無 × OK／キャンセル、Esc、閉じる、Ask の待ち方） | SA15〜SA19 | 8 | 8 | 0 |
| `ScopeViewTests`（ゼロをまたぐ位置、縦の位置、サンプル数と大きさごとの描画） | SA20〜SA23 | 8 | 8 | 0 |
| 合計 | | 34 | 34 | 0 |

- 行（C0）100%、分岐（C1）は自作のコードすべてで 100%。
- `dotnet build MusicSoftware.slnx --no-incremental -warnaserror` で警告 0。既存のテストに失敗なし。
- Windows・macOS の結果は PR の CI で確認する。

### 3.1 テスト項目

| No | 内容 | 期待 |
|---|---|---|
| SA01 | 共通サービス・モードが null | ArgumentNullException |
| SA02 | 共通サービスから作る | シンセのモード（Id=synth）と `SynthView` ができ、DataContext は ViewModel |
| SA03 | 準備中のモードを渡す | 「準備中」の画面 |
| SA04 | シンセでも準備中でもない ViewModel | InvalidOperationException |
| SA05 | ViewModel が null／設計用の作成 | 例外／オシロスコープは動かない |
| SA06 | 表示 | 8つの欄（ユニゾン・エフェクトを含む）、つまみ34個、選んだプリセット、オクターブ、鍵盤（3オクターブ）。VST3 楽器は灰色の欄と理由を出す。描ける |
| SA07 | 音を変える | 「＊編集中」が出る |
| SA08 | オクターブの −／＋ をクリック | オクターブと鍵盤の左端が変わる |
| SA09 | コード演奏のオン／オフ、コードと転回形を選ぶ | オフでは選択欄が使えない。選んだ値が ViewModel へ入る |
| SA10 | つまみ・波形の選択欄・アルペジエーターを操作／ViewModel を変える | ViewModel へ入る／つまみに出る |
| SA25 | ユニゾンのつまみ3つ、コーラス・ディレイ・リバーブのチェックとつまみを操作／ViewModel を変える（Issue #187） | ViewModel へ入る／つまみに出る。チェックを入れるまでエフェクトのつまみは押せない |
| SA11 | プリセットを選ぶ | 読み込まれる。組み込みのプリセットでは「削除」を押せない |
| SA12 | 画面の鍵盤を押す・離す | 押した音が鳴り（押されたノートに入る）、離すと止まる |
| SA13 | オシロスコープ | 表示中だけ更新のタイマーが動く。1回分の更新で波形が変わり描ける。外すと止まる |
| SA14 | 「保存」をクリック → 名前を入れて OK | 名前を聞く画面が開き、その名前で保存され選ばれる |
| SA15 | 名前の入力画面を開く | 初めの名前が全部選ばれた状態。40文字まで。空欄なら空の名前 |
| SA16 | 親あり／なし × OK／キャンセル（4通り） | OK なら入力した名前、キャンセルなら null |
| SA17 | Esc／ほかのキー／先に処理された Esc | Esc だけで閉じて null |
| SA18 | OK を押さずに閉じる | null |
| SA19 | `Ask`（閉じるまで待つ） | OK なら名前、キャンセルなら null |
| SA20 | ゼロをまたぐ位置を探す | 前半で負→0以上になる位置。見つからなければ 0 |
| SA21 | サンプルを縦の位置に直す | +1 が上、範囲外は端に寄せる |
| SA22 | サンプル数（1024／1／0）・幅 0・高さ 0 で描く | どれも例外なく描ける |
| SA23 | サンプルが null | 描ける |
| SA24 | VST3 楽器：Plugin なし／使えない／使える（3通り） | 使えないときだけ灰色の欄（押せない選択欄・ボタン）と注記・理由のツールチップを出す |

## 4. 判定条件・複合条件の網羅

### 4.1 SynthModeViewFactory.CreateView（ViewModel の種類）

| ViewModel | 結果 | テスト |
|---|---|---|
| `SynthViewModel` | `SynthView` | SA02 |
| `PlaceholderViewModel` | 準備中の画面 | SA03 |
| それ以外 | InvalidOperationException | SA04 |

### 4.2 PresetNameWindow.ShowAsync（親の有無）× 結果

| 親がある | 押したボタン | 出し方 | 結果 | テスト |
|---|---|---|---|---|
| 真 | OK | 親の上にモーダル | 入力した名前 | SA16 |
| 真 | キャンセル | 親の上にモーダル | null | SA16 |
| 偽 | OK | 単独のウィンドウ | 入力した名前 | SA16・SA19 |
| 偽 | キャンセル | 単独のウィンドウ | null | SA16・SA19 |

キー操作（`e.Key == Escape`）：Esc（真）で閉じる、A（偽）では閉じない（SA17）。入力欄などが先に処理した（Handled の）キーはここへ届かないため閉じない（SA17）。

### 4.3 ScopeView.FindTriggerIndex（`samples[i - 1] < 0 && samples[i] >= 0`、前半だけ探す）

| 前が負 | 今が 0 以上 | 結果 | テスト |
|---|---|---|---|
| 真 | 真 | その位置 | SA20（`0.5, -0.5, 0, …` → 2） |
| 真 | 偽 | 探し続ける（見つからなければ 0） | SA20（すべて負） |
| 偽 | ― | 探し続ける（見つからなければ 0） | SA20（すべて正）。またぐのが後半だけのときも 0 |

### 4.4 ScopeView.Render（`samples.Length < 2 || 幅 <= 0 || 高さ <= 0` なら線を描かない）

| サンプル 2 未満 | 幅 0 以下 | 高さ 0 以下 | 線を描く | テスト |
|---|---|---|---|---|
| 真 | ― | ― | 描かない | SA22（1・0）、SA23（null） |
| 偽 | 真 | ― | 描かない | SA22（幅 0） |
| 偽 | 偽 | 真 | 描かない | SA22（高さ 0） |
| 偽 | 偽 | 偽 | 描く | SA22（1024） |

### 4.5 その他の判定

| 場所 | 条件 | 通した値 |
|---|---|---|
| コードの選択欄の `IsEnabled` | `ChordEnabled` | 偽（使えない）・真（使える）（SA09） |
| 「＊編集中」の `IsVisible` | `IsModified` | 偽・真（SA07） |
| オシロスコープのタイマー | 画面に出ているか | 出す前・出した後・外した後（SA13） |
| 「削除」の使えるか | `CanDeletePreset`（ViewModel） | 組み込み（使えない）（SA11）。使える場合は ViewModel のテストで確認済み |
| `EnteredName` | `Text ?? ""` | 文字あり・null（SA15） |
| VST3 楽器の灰色の欄の `IsVisible` | `!ShowPlugin`（`Plugin?.IsAvailable == true`） | Plugin なし・使えない（出す）、使える（出さない）（SA24） |

## 5. 手動テスト（Mac 実機、PR 1b で外枠に組み込んだ後）

Mac対応_テスト仕様書 5章の MM-08〜MM-10 で行う。
