using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Help;

/// <summary>
/// 新機能ツアーの1か所。ある版で追加・変更された機能を、機能ツアーと同じコーチマークで案内する。
/// </summary>
/// <param name="Id">案内の名前（「見た」と記録するための、ほかと重ならない文字列。例 "0.14.0.statusBar"）</param>
/// <param name="Version">追加・変更した版（CHANGELOG.md の見出しと同じ本体の版数。例 "0.14.0"）</param>
/// <param name="Step">案内する場所と文</param>
public sealed record WhatsNewTourItem(string Id, string Version, TourStep Step);

/// <summary>
/// 更新して最初の起動のときに、その版で追加・変更された場所だけを案内する「新機能ツアー」（docs/02_詳細設計書.md 2.24）。
/// 案内の定義は <see cref="Items"/> に版ごとに持ち、画面に見える機能を足す・変える PR はここへ項目を足す（docs/新機能ツアーの決まり.md）。
/// </summary>
public static class WhatsNewTour
{
    /// <summary>オーディオ編集モードの ID（Core からはモードのプロジェクトを参照できないため文字で持つ。FeatureTour と同じ）</summary>
    private const string AudioEditId = "audioedit";
    /// <summary>素材ブラウザのモードID（FeatureTour と同じ。素材ブラウザは Core の ModeIds に定数がない）</summary>
    private const string BrowserModeId = "browser";

    /// <summary>最初の案内（吹き出しを中央に出す）の見出し</summary>
    public const string IntroTitle = "新しい機能・変更点";

    /// <summary>版ごとの案内（古い版から順に。同じ版の中は案内する順）</summary>
    public static IReadOnlyList<WhatsNewTourItem> Items { get; } = new[]
    {
        new WhatsNewTourItem("0.14.0.statusBar", "0.14.0", new TourStep(null, TourTargets.StatusBar, "ステータスバー：再生中・すべての音を止める",
            "音が鳴っているモードを「再生中: プレイヤー、シーケンサー」のように出し、押すとそのモードへ移ります。■（Ctrl+.、Mac は ⌘.）で録音以外の音をまとめて止められます。")),
        new WhatsNewTourItem("0.14.0.fileMenu", "0.14.0", new TourStep(null, TourTargets.FileMenu, "ファイルメニュー",
            "「新規」「開く」「保存」「名前を付けて保存」「書き出し」と「最近使ったファイル」（モードをまたいで 10 件）をまとめました。Ctrl+N／O／S はどのモードでも同じ働きです。曲ファイル（.msproj）はダブルクリックやドラッグ＆ドロップでも開けます。")),
        new WhatsNewTourItem("0.14.0.settings", "0.14.0", new TourStep(null, TourTargets.ToolsMenu, "設定：表示の大きさ・低遅延・自動保存",
            "「ツール → 設定」で、画面の表示の大きさ（90〜150%）、音の遅れが少ない「低遅延（排他モード）」、自動保存の間隔を選べます。自動保存した作業は、アプリが途中で終わっても次の起動で元に戻せます。")),
        new WhatsNewTourItem("0.14.0.stemsGpu", "0.14.0", new TourStep(ModeIds.Player, TourTargets.PlayerStems, "パート分離：GPU で速く",
            "パート分離が GPU でも動くようになりました。分離の窓の「計算」で「自動」か「CPU だけ」を選べます。分離中に窓を閉じても、進み具合はステータスバーに出ます。")),
        new WhatsNewTourItem("0.14.0.sequencerAssist", "0.14.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerAssist, "シーケンサー：入力補助・定番の進行",
            "右端の「入力補助」で、コード・キーの入力、番号で入力、コードトラック・自動伴奏のパネルが開きます。「定番の進行」で王道進行・小室進行など 10 種類を今のキーで入れられます。")),
        new WhatsNewTourItem("0.14.0.sequencerTracks", "0.14.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerTracks, "シーケンサー：トラック・音声の録音と編集",
            "トラックを 32 本まで使えます（「縮小」で 1 行表示）。音声トラックは行の ⏺ で録音待ちにして伴奏を聴きながら録れ、クリップは端のドラッグで縮める・Ctrl+T で分割・フェード・音量の変更ができます。")),
        new WhatsNewTourItem("0.14.0.manual", "0.14.0", new TourStep(null, TourTargets.Help, "ヘルプ：説明書（PDF）",
            "「ヘルプ → 説明書（PDF）」で画面の写真付きの説明書を開けます。この案内は「ヘルプ → この版の新機能ツアー」でいつでも見直せます。")),
        new WhatsNewTourItem("0.15.0.licenses", "0.15.0", new TourStep(null, TourTargets.Help, "ヘルプ：ライセンス一覧",
            "「ヘルプ → バージョン情報」の「ライセンス一覧…」で、同梱しているライブラリ・音源・フォント・AI モデル・外部ツールの名前とライセンスをすべて確認できます。")),
        // モードの "sampler" は FeatureTour の SamplerId と同じ値（Core からサンプラーの SamplerMode.Id は参照できないため）
        new WhatsNewTourItem("0.15.0.samplerPads", "0.15.0", new TourStep("sampler", TourTargets.SamplerPads, "サンプラー：パッドの入れ替え・調整",
            "パッドをドラッグすると入れ替え、Ctrl（Mac は ⌘）を押しながらだとコピーになります。右クリックでもコピー・貼り付け・入れ替えができます。パッドごとにパン・音程・微調整・逆再生と「同時に鳴らさない組」（開いたハイハットを閉じた音で止めるなど）を設定できます。")),
        new WhatsNewTourItem("0.15.0.exportRange", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerExport, "シーケンサー：書き出しの範囲・周波数・曲の情報",
            "「ファイル ▾」の「音声に書き出し…」で、ループ範囲や小節を指定して一部だけを書き出せます。周波数（44.1kHz／48kHz）と最後の余韻の長さも選べ、曲名・作者名をファイルに書き込めます。")),
        new WhatsNewTourItem("0.15.0.pianoRollEditing", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "ピアノロール：右クリックメニュー・複製・拡大",
            "音の上で右クリックすると、コピー・複製・クオンタイズ・強さ・長さ・1オクターブ上下のメニューが出ます（右ドラッグは今までどおり消しゴム）。Ctrl+D（Mac は ⌘D）で選んだ音をすぐ後ろへ複製、数字キー 1〜4 で選択・鉛筆・消しゴム・コードを切り替えられます。Alt（Mac は Option）＋ホイールで縦、下の「−／＋／全体」で横の拡大と全体の表示ができます。")),
        new WhatsNewTourItem("0.15.0.recorderMeter", "0.15.0", new TourStep(ModeIds.Recorder, TourTargets.RecorderMeter, "録音：メーターのピークと音割れの印",
            "細い線がいちばん大きかった位置を 2 秒残します。右端が赤く点いたら音が割れています（押すと消えます）。録音中に割れた録音は一覧に「割れあり」と出ます。録音前は入力の大きさが「小さすぎ・ちょうどよい・大きすぎ」で分かります。")),
        new WhatsNewTourItem("0.15.0.sequencerArrange", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerArrange, "シーケンサー：アレンジ画面",
            "「アレンジ」で全トラックを 1 行ずつ時間軸に並べ、どのトラックが何小節目から鳴るかを一目で確かめられます。帯をダブルクリックするとそのトラックのピアノロールが開きます。Ctrl+ホイール（Mac は ⌘+ホイール）で拡大、「全体を表示」で曲全体に戻ります。")),
        new WhatsNewTourItem("0.15.0.statusNotices", "0.15.0", new TourStep(null, TourTargets.StatusBar, "ステータスバー：お知らせの履歴",
            "失敗は赤、注意は橙で出し、× で閉じるまで消えません。左の「⚠ 数字」はまだ見ていない注意・失敗の数です。お知らせを押すと、直近 50 件を時刻つきで読み返せます（「ヘルプ → お知らせの履歴」でも開けます）。")),
        new WhatsNewTourItem("0.15.0.midiDevices", "0.15.0", new TourStep(null, TourTargets.StatusBar, "ステータスバー：MIDI キーボード",
            "アプリを起動したあとに MIDI キーボードをつないでも、自動で使えるようになりました。右下の「MIDI: 機器名」は弾くと丸が光り、押すと使う機器を選べます。鍵盤とパッドなど、つないだ機器を同時に使えます。")),
        new WhatsNewTourItem("0.15.0.audioEditUndo", "0.15.0", new TourStep(AudioEditId, TourTargets.AudioEditOpen, "オーディオ編集・プレイリスト：1手ずつ元に戻す",
            "打点の印や音程の帯を動かしたあと、Ctrl+Z（Mac は ⌘Z）で1手ずつ戻せます（やり直しは Ctrl+Y）。「編集を確定」「最初に戻す」も直前の1回分は戻せます。プレイヤーのプレイリストの追加・削除・並べ替えも同じキーで戻せます。")),
        new WhatsNewTourItem("0.15.0.synthUnisonEffects", "0.15.0", new TourStep(ModeIds.Synth, TourTargets.SynthSections, "シンセサイザー：ユニゾンとエフェクト",
            "音作りの欄に「ユニゾン」（同じ音を重ねて厚くする・左右に広げる）と「エフェクト」（コーラス・ディレイ・リバーブ）が加わりました。欄が入りきらないときは ◀ ▶ で切り替えます。設定はプリセットに保存され、シーケンサーで同じ音色を使ったときも同じように鳴ります。")),
        new WhatsNewTourItem("0.15.0.stemsResults", "0.15.0", new TourStep(ModeIds.Player, TourTargets.PlayerStems, "パート分離：分離済みの曲から開き直す",
            "分離の窓に「分離済みの曲」の一覧が出て、選ぶだけで前に分けた曲を開けます。プレイリストでは分離済みの曲に「済」の印が付き、同じ曲をもう一度分離しようとすると、開くか分離し直すかを尋ねます。")),
        new WhatsNewTourItem("0.15.0.playerPractice", "0.15.0", new TourStep(ModeIds.Player, TourTargets.PlayerPractice, "プレイヤー：練習の区間・曲ごとの記憶",
            "波形の上をドラッグすると A-B の区間を決められ、区間の端をドラッグで直せます。「練習」を開くと、区間に名前を付けて曲ごとに保存したり、くり返すたびに少しずつ速くしたり、キーと速度を曲ごとに覚えたりできます。10分以上の曲は前回の続きから再生します。")),
        new WhatsNewTourItem("0.15.0.musicXml", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerExport, "シーケンサー：楽譜を MusicXML でやり取り",
            "「ファイル ▾」の「MusicXML 書き出し」で、ドラム以外のトラックを MuseScore などの楽譜ソフトで開ける形にできます（コード名・TAB の弦とフレットつき）。「MusicXML 読み込み」では、もらった譜面を新しいトラックとして追加します。Windows 版でも楽譜欄の「PDF に書き出す」で PDF にできます。")),
        new WhatsNewTourItem("0.15.0.dataStorage", "0.15.0", new TourStep(null, TourTargets.ToolsMenu, "設定：データと容量",
            "「ツール → 設定 → データと容量…」で、録音・パート分離・AI モデルなどの置き場所と使っている容量を確かめられます。AI モデルとログは消せます。設定を初期値に戻す、設定・キー割り当て・音色・キットを 1 つのファイルに書き出して別の PC で読み込む、もできます。")),
        new WhatsNewTourItem("0.15.0.builtInLoops", "0.15.0", new TourStep(BrowserModeId, TourTargets.BrowserSearch, "素材ブラウザ：内蔵ループ",
            "ドラム・ベース・コード・メロディ・効果音のループを 48 個入れました。場所「内蔵ループ（…）」やタグで絞り込み、試聴してシーケンサーなどへ読み込めます。ファイル名にテンポ（例 120bpm）とキーが入っています。")),
        new WhatsNewTourItem("0.15.0.synthPresets", "0.15.0", new TourStep(ModeIds.Synth, TourTargets.SynthPreset, "シンセサイザー：内蔵の音色が 25 種類に",
            "ベース・リード・パッド・鍵盤・効果音の音色を 3 つずつ足しました（サブベース・エレピ・風の音など）。プリセットの一覧から選べます。")),
        new WhatsNewTourItem("0.15.0.midiPedalRecording", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "MIDI 録音：ペダル・ピッチベンドも記録",
            "MIDI キーボードで録音すると、サステインペダル・ピッチベンド・モジュレーションの動きも記録し、ピアノロールの下のオートメーションの欄にレーンとして出ます。レーンは描いて直せ、再生・音声の書き出し・MIDI ファイルの読み書きにも反映されます。")),
        new WhatsNewTourItem("0.15.0.mixerMeters", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerMixer, "ミキサー：数値・音割れ・ラウドネス",
            "フェーダーの下の数値をダブルクリックすると音量を dB で入力できます。メーターにはいちばん大きかった値と、0 dB を超えたときの赤い印（押すと消える）が出ます。マスターには再生中のラウドネス（LUFS）が出ます。")),
        new WhatsNewTourItem("0.15.0.audioLoad", "0.15.0", new TourStep(null, TourTargets.StatusBar, "ステータスバー：音声処理の負荷",
            "右下に音声処理の負荷（%）が出ます。処理が追いつかず音が途切れたときは「バッファを大きく…」が出て、押すと設定を開けます。")),
        new WhatsNewTourItem("0.15.0.trackMenu", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerTracks, "シーケンサー：トラックの複製・並べ替え・色",
            "トラックを右クリックすると、名前の変更・複製・上下への移動・色・設定・削除ができます（チャンネルラック・ミキサーでも同じメニューです）。左の番号の色帯を上下にドラッグすると並べ替え、F2 でその場で名前を変えられます。")),
        new WhatsNewTourItem("0.15.0.audioEditCut", "0.15.0", new TourStep(AudioEditId, TourTargets.AudioEditOpen, "オーディオ編集：切り貼り",
            "3つ目のページ「切り貼り」で、録音の前後を切る・一部を消して詰める・無音にする・フェード・音量をそろえるができます。「前後の無音を切る」で自動でも切れます。録音・エフェクトの録音一覧で「編集…」を押すと、このページで開きます。")),
        new WhatsNewTourItem("0.15.0.synthCapture", "0.15.0", new TourStep(ModeIds.Synth, TourTargets.SynthCapture, "シンセサイザー：演奏を残す・音を録る",
            "「演奏を残す」で、録音していなくても直前に弾いたフレーズを同じ音色の新しいトラックとしてシーケンサーへ送れます。「⏺ 音を録る」で音を WAV に録り、「送る ▾」でサンプラーのパッドや録音の一覧などへ送れます。")),
        new WhatsNewTourItem("0.15.0.stemsPractice", "0.15.0", new TourStep(ModeIds.Player, TourTargets.PlayerStems, "パート分離：速度・キー・A-B で練習",
            "分離の窓の「パートごとに聞く」で、プレイヤーと同じ速度・キーの変更と A-B リピートを使えます。ギターだけ消して遅くし、難しい所をくり返す、といった練習ができます。")),
        new WhatsNewTourItem("0.15.0.recorderClick", "0.15.0", new TourStep(ModeIds.Recorder, TourTargets.RecorderRecord, "録音：メトロノームとカウントイン",
            "通常の録音でも、録音ボタンの下の行でメトロノームとカウントイン（1・2小節）を使えます。カウントインのあと、聞こえた1拍目から録音が始まります（メトロノームの音は録音に入りません）。「曲のテンポに合わせる」でシーケンサーの曲のテンポと拍子を取り込めます。")),
        new WhatsNewTourItem("0.15.0.tempoMeterChanges", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "シーケンサー：曲の途中でテンポ・拍子を変える",
            "ルーラーを右クリックして「この小節のテンポ・拍子を変える…」を選ぶと、その小節から先のテンポや拍子を変えられます（変わる所にはルーラーに「♩=90」「3/4」の印が出て、印のダブルクリックで直せます）。テンポ欄の横の「タップ」を拍に合わせて 4 回以上押すと、曲の最初のテンポが決まります。MIDI ファイルの途中のテンポ・拍子の変化も読み込めます。")),
        new WhatsNewTourItem("0.15.0.clipTempoSync", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "シーケンサー：音声クリップを曲のテンポに合わせる",
            "音声トラックのクリップを右クリックして「曲のテンポに合わせる」を選ぶと、音の高さを変えずに伸び縮みして、曲のテンポ（途中の変化も）どおりに鳴ります。元のテンポは「自動で調べる」か一覧から選べます。素材ブラウザで BPM の分かるループを置くと、最初から合わせて鳴ります。")),
        new WhatsNewTourItem("0.15.0.freeSpace", "0.15.0", new TourStep(ModeIds.Recorder, TourTargets.RecorderRecord, "録音：空き容量の確認",
            "録音・書き出し・パート分離・YouTube 取り込みを始める前に、保存先の空き容量が足りないおそれがあればお知らせします。録音中に空きが少なくなるとステータスバーでお知らせし、ほとんど無くなったら録音を止めてそこまでを保存します。")),
        new WhatsNewTourItem("0.15.0.playlists", "0.15.0", new TourStep(ModeIds.Player, TourTargets.PlayerPlaylists, "プレイヤー：プレイリストを複数・まとめて操作",
            "名前を付けたプレイリストをいくつも持てます（「＋」で追加、選ぶと切り替え）。Shift・Ctrl（Mac は ⌘）で何曲も選んで、削除・↑↓・送るをまとめてできます。ファイルが見つからない曲は灰色で残り、右クリックの「場所を探す…」で選び直せます。")),
        new WhatsNewTourItem("0.15.0.taskProgress", "0.15.0", new TourStep(null, TourTargets.StatusBar, "ステータスバー：時間のかかる処理の進み具合",
            "書き出し・パート分離・URL 取り込みなどの進み具合を、どのモードにいても右下の棒で見られます（タスクバーのアイコン、Mac は Dock にも出ます）。処理中もほかのモードは使えます。アプリを手前に出していないときに終わると、タスクバーのボタンが点滅（Mac は Dock のアイコンが跳ねる）して知らせます（「ツール → 設定」で切れます）。")),
        new WhatsNewTourItem("0.15.0.stemsBatch", "0.15.0", new TourStep(ModeIds.Player, TourTargets.PlayerStems, "パート分離：まとめて分離",
            "分離の窓の「曲を選ぶ…」で複数の曲を選ぶと、選んだ順に1曲ずつ分離します。分離済みの曲は飛ばし、うまくいかなかった曲があっても次の曲へ進むので、PC を使わない間にまとめて処理できます。")),
        new WhatsNewTourItem("0.15.0.barsMarkers", "0.15.0", new TourStep(ModeIds.Sequencer, TourTargets.SequencerMarkers, "シーケンサー：小節の挿入・削除とマーカー",
            "ルーラーを右クリックして「この小節にマーカーを置く…」で「Aメロ」「サビ」などの目印を付けられ、「マーカー ▾」から再生位置をそこへ移せます。「編集 ▾」→「小節」（アレンジ画面のボタン・ルーラーの右クリックにも）で、ループ範囲の小節を全トラックまとめて空けたり、消して詰めたり、くり返したり、切り取り・コピー・貼り付けしたりできます。アレンジ画面のマーカーの帯をクリックすると、マーカーの間がループ範囲になります。")),
        new WhatsNewTourItem("0.15.0.keyHints", "0.15.0", new TourStep(null, TourTargets.Help, "ヘルプ：キーの一覧",
            "ボタンにマウスを乗せると、説明の後ろに今のキー（「再生・停止（Space）」など）が出ます。「ツール → キー割り当て」でキーを変えると、この表示も変わります。「ヘルプ → キーの一覧…」で、今のモードで使えるキーをまとめて見られます。")),
        new WhatsNewTourItem("0.15.0.emptyListHints", "0.15.0", new TourStep(ModeIds.Recorder, TourTargets.RecorderRecordings, "一覧が空のときの案内",
            "録音一覧・素材ブラウザ・サンプラーの保存したキット・ミキサーのエフェクト欄・ピアノロールが空のときに、次にすることを薄い文字で出すようにしました。素材ブラウザで絞り込みのせいで何も出ないときは「絞り込みを外す」、新しい曲のピアノロールでは「サンプル曲を開く」をその場で押せます。")),
        new WhatsNewTourItem("0.15.0.findFeature", "0.15.0", new TourStep(null, TourTargets.Help, "ヘルプ：機能を探す",
            "「ヘルプ → 機能を探す…」（Ctrl+Shift+P）で、機能を名前の一部で探せます。「書き出し」「ループ」などと入れて Enter を押すと、その場で実行するか、ボタンのある場所へ切り替えて枠で示します。")),
    };

    /// <summary>
    /// 更新して最初の起動で案内する項目を選ぶ（<see cref="WhatsNewPolicy.SelectEntries"/> と同じ版の範囲から、まだ見ていないものだけ。古い版から順）。
    /// <list type="bullet">
    /// <item>今の版が読めない → 出さない</item>
    /// <item>前に見た版の記録がない → 以前に使っていたなら今の版の本体と同じ版の項目。初めての起動なら出さない（初回の機能ツアーで全体を見るため）</item>
    /// <item>前に見た版の記録がある → 読めない、または今の版より新しくない（同じ・古い）なら出さない。
    /// それ以外は「前に見た版より新しく、今の版の本体以下」の項目</item>
    /// <item>どの場合も、版が読めない項目と、見たと記録した項目は出さない（開発者版を続けて更新しても同じ案内を繰り返さない）</item>
    /// </list>
    /// </summary>
    /// <param name="items">案内の定義</param>
    /// <param name="lastSeenVersion">前に変更点を見た版（記録がなければ null）</param>
    /// <param name="usedBefore">以前に起動したことがあるか</param>
    /// <param name="currentVersion">今の版</param>
    /// <param name="seenIds">見たと記録した案内の名前（null は記録なし）</param>
    public static IReadOnlyList<WhatsNewTourItem> Select(
        IReadOnlyList<WhatsNewTourItem> items, string? lastSeenVersion, bool usedBefore, string currentVersion, IReadOnlyCollection<string>? seenIds)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!AppVersionNumber.TryParse(currentVersion, out AppVersionNumber current))
        {
            return Array.Empty<WhatsNewTourItem>();
        }

        Func<AppVersionNumber, bool> inRange;
        if (lastSeenVersion is null)
        {
            if (!usedBefore)
            {
                return Array.Empty<WhatsNewTourItem>();
            }

            inRange = v => v.Release == current.Release;
        }
        else
        {
            if (!AppVersionNumber.TryParse(lastSeenVersion, out AppVersionNumber lastSeen) || current.CompareTo(lastSeen) <= 0)
            {
                return Array.Empty<WhatsNewTourItem>();
            }

            inRange = v => v.CompareTo(lastSeen) > 0 && v.Release <= current.Release;
        }

        return items
            .Select(item => (item, ok: AppVersionNumber.TryParse(item.Version, out AppVersionNumber v), v))
            .Where(x => x.ok && inRange(x.v) && (seenIds is null || !seenIds.Contains(x.item.Id)))
            .OrderBy(x => x.v)
            .Select(x => x.item)
            .ToList();
    }

    /// <summary>
    /// 「ヘルプ → この版の新機能ツアー」で見せる項目：今の版の本体以下で、項目がある最も新しい版の項目（定義の順）。なければ空。
    /// </summary>
    public static IReadOnlyList<WhatsNewTourItem> Latest(IReadOnlyList<WhatsNewTourItem> items, string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!AppVersionNumber.TryParse(currentVersion, out AppVersionNumber current))
        {
            return Array.Empty<WhatsNewTourItem>();
        }

        var candidates = items
            .Select(item => (item, ok: AppVersionNumber.TryParse(item.Version, out AppVersionNumber v), v))
            .Where(x => x.ok && x.v.Release <= current.Release)
            .ToList();
        if (candidates.Count == 0)
        {
            return Array.Empty<WhatsNewTourItem>();
        }

        Version newest = candidates.Max(x => x.v.Release)!;
        return candidates.Where(x => x.v.Release == newest).Select(x => x.item).ToList();
    }

    /// <summary>
    /// 初めての起動で「見た」ことにする項目の名前（今の版の本体以下のもの）。
    /// 初回の機能ツアーで全体を見るので、あとで開発者版を更新したときに、入れた時点からあった案内を出さないようにする。
    /// </summary>
    public static IReadOnlyList<string> KnownAtFirstLaunch(IReadOnlyList<WhatsNewTourItem> items, string currentVersion)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (!AppVersionNumber.TryParse(currentVersion, out AppVersionNumber current))
        {
            return Array.Empty<string>();
        }

        return items
            .Where(item => AppVersionNumber.TryParse(item.Version, out AppVersionNumber v) && v.Release <= current.Release)
            .Select(item => item.Id)
            .ToList();
    }

    /// <summary>
    /// 案内する場所の並びを作る：最初に「新しい機能・変更点」（吹き出しを中央に出す）を置き、そのあとに各項目。項目がなければ空。
    /// </summary>
    public static IReadOnlyList<TourStep> BuildSteps(IReadOnlyList<WhatsNewTourItem> selected)
    {
        ArgumentNullException.ThrowIfNull(selected);
        if (selected.Count == 0)
        {
            return Array.Empty<TourStep>();
        }

        string first = selected[0].Version;
        string last = selected[^1].Version;
        string versions = first == last ? $"バージョン {first}" : $"バージョン {first}～{last}";
        var intro = new TourStep(null, null, IntroTitle,
            $"{versions} で追加・変更された {selected.Count} か所を順に案内します（「次へ」または → キー）。いつでも「スキップ」（Esc）で終われます。\nこの案内は「ヘルプ → この版の新機能ツアー」で見直せます。");
        return new[] { intro }.Concat(selected.Select(item => item.Step)).ToList();
    }
}
