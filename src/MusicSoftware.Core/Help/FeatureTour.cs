using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Help;

/// <summary>機能ツアーの1か所（コーチマーク1つ）。</summary>
/// <param name="ModeId">案内の前に切り替えるモード（null なら切り替えない）</param>
/// <param name="TargetId">明るく囲む部品の目印（画面の部品に付けた CoachMark.Id。null なら囲まずに吹き出しを中央に出す）</param>
/// <param name="Title">吹き出しの見出し</param>
/// <param name="Text">吹き出しの説明</param>
public sealed record TourStep(string? ModeId, string? TargetId, string Title, string Text);

/// <summary>
/// 機能ツアー：アプリの主な機能を、画面を切り替えながらコーチマーク（暗くした画面の中で部品を明るく囲み、横に吹き出しを出す）で案内する。
/// 順番と文はここだけに持ち、WPF 版・Mac 版で共通に使う。部品の目印は <see cref="TourTargets"/>。
/// </summary>
public static class FeatureTour
{
    // Core から参照できないモードの ID（各モードの SamplerMode.Id などと同じ値。Mac 版の画面のテストで一致を確かめる）
    private const string SamplerId = "sampler";
    private const string AudioEditId = "audioedit";
    private const string BrowserId = "browser";

    /// <summary>案内する場所（案内する順）</summary>
    public static IReadOnlyList<TourStep> Steps { get; } = new[]
    {
        new TourStep(null, TourTargets.Menu, "機能ツアーへようこそ",
            "主な機能を順に案内します（「次へ」または → キー）。いつでも「スキップ」（Esc）で終われます。\nいちばん上のメニューでは、元に戻す・設定・キー割り当て・スマホから取り込み・ヘルプを使えます。"),
        new TourStep(ModeIds.Player, TourTargets.Modes, "モードの切り替え",
            "ここにモードの画面が並びます。上のタブを押すか Ctrl+1～7 で、プレイヤー・シンセ・シーケンサーなどを切り替えます。タブはドラッグで並べ替えたり、別のウィンドウに切り離したりできます。"),
        new TourStep(ModeIds.Player, TourTargets.PlayerAdd, "プレイヤー：曲を追加",
            "「＋ 曲」「＋ フォルダ」で音楽ファイルを追加し、ダブルクリックで再生します。「＋ URL」でリンクから取り込むこともできます。"),
        new TourStep(ModeIds.Player, TourTargets.PlayerStems, "プレイヤー：パート分離",
            "曲をボーカル・ドラム・ベース・その他に分けます。分けたパートは、カラオケ用に書き出したり、シーケンサーのトラックやサンプラーのパッドに送ったりできます。"),
        new TourStep(ModeIds.Player, TourTargets.PlayerEqualizer, "プレイヤー：イコライザー",
            "10 バンドで音質を変えます。キー・速度の変更やコード表示も、このモードで使えます。"),
        new TourStep(ModeIds.Synth, TourTargets.SynthPreset, "シンセサイザー：音色",
            "プリセットから音色を選び、下のつまみで音を作ります。作った音は保存でき、シーケンサーの音色にも使えます。"),
        new TourStep(ModeIds.Synth, TourTargets.SynthKeyboard, "シンセサイザー：鍵盤",
            "鍵盤をクリックするか、PC のキーボード（A～L・W/E/T/Y/U/O/P）や MIDI キーボードで演奏します。"),
        new TourStep(ModeIds.Sequencer, TourTargets.SequencerAddTrack, "シーケンサー：トラック",
            "「＋トラック」で楽器を足します。生楽器の音（GM）・シンセ・サンプラーの音色を選べます。"),
        new TourStep(ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "シーケンサー：ピアノロール",
            "ここをクリックして音を置き、曲を作ります。Space で再生・停止します。"),
        new TourStep(ModeIds.Sequencer, TourTargets.SequencerChannelRack, "シーケンサー：チャンネルラック",
            "ドラムをマス目で打ち込む画面に切り替えます。ミキサーや楽譜・TAB 譜の表示もこの並びから選べます。"),
        new TourStep(ModeIds.Sequencer, TourTargets.SequencerExport, "シーケンサー：書き出し",
            "「ファイル ▾」の「音声に書き出し…」で、できた曲を WAV などの音声ファイルにします。曲そのものは同じ一覧の「保存」で .msproj に残します。"),
        new TourStep(ModeIds.Recorder, TourTargets.RecorderRecord, "録音・エフェクト：録音",
            "入力デバイスを選んで「⏺ 録音」で録音します。録音は一覧に入り、再生・名前の変更・MP3 への変換ができます。"),
        new TourStep(ModeIds.Recorder, TourTargets.RecorderEffects, "録音・エフェクト：エフェクト",
            "リバーブ・コンプレッサー・ギターアンプなどを上から順にかけます。録音中のモニターや、録音済みのファイルにも使えます。"),
        new TourStep(SamplerId, TourTargets.SamplerPads, "サンプラー：パッド",
            "音を 16 個のパッドに入れて、クリックや 1234/QWER/ASDF/ZXCV のキーで鳴らします。"),
        new TourStep(AudioEditId, TourTargets.AudioEditOpen, "オーディオ編集",
            "録音などを開いて、リズムのずれ（タイミング）や音程を直します。元のファイルは変更しません。"),
        new TourStep(BrowserId, TourTargets.BrowserSearch, "素材ブラウザ",
            "ループ・音色・キットなどを検索して試聴し、各モードへ読み込みます。"),
        new TourStep(null, TourTargets.Help, "ヘルプ",
            "操作の説明は「ヘルプ → 使い方」で読めます。このツアーは「ヘルプ → 機能ツアー」でいつでも見直せます。これで案内は終わりです。"),
    };
}

/// <summary>機能ツアーで囲む部品の目印（画面の部品に CoachMark.Id として付ける値）。</summary>
public static class TourTargets
{
    /// <summary>メイン画面のメニュー</summary>
    public const string Menu = "app.menu";

    /// <summary>メイン画面のモード画面の並び（タブ）</summary>
    public const string Modes = "app.modes";

    /// <summary>ヘルプのメニュー</summary>
    public const string Help = "app.help";

    /// <summary>ファイルのメニュー（新機能ツアー 0.14.0）</summary>
    public const string FileMenu = "app.fileMenu";

    /// <summary>ツールのメニュー（設定。新機能ツアー 0.14.0）</summary>
    public const string ToolsMenu = "app.toolsMenu";

    /// <summary>メイン画面のステータスバー（再生中・すべての音を止める・出力デバイス。新機能ツアー 0.14.0）</summary>
    public const string StatusBar = "app.statusBar";

    /// <summary>プレイヤーの「＋ 曲」</summary>
    public const string PlayerAdd = "player.add";

    /// <summary>プレイヤーの「パート分離」</summary>
    public const string PlayerStems = "player.stems";

    /// <summary>プレイヤーの「練習」（区間の保存・曲ごとの記憶）</summary>
    public const string PlayerPractice = "player.practice";

    /// <summary>プレイヤーのイコライザー</summary>
    public const string PlayerEqualizer = "player.equalizer";

    /// <summary>プレイヤーのプレイリストの切り替え（新機能ツアー 0.15.0）</summary>
    public const string PlayerPlaylists = "player.playlists";

    /// <summary>プレイヤーのプレイリストの「＋ URL」（機能を探す、Issue #191）</summary>
    public const string PlayerUrl = "player.url";

    /// <summary>シンセのプリセット</summary>
    public const string SynthPreset = "synth.preset";

    /// <summary>シンセの鍵盤</summary>
    public const string SynthKeyboard = "synth.keyboard";

    /// <summary>シンセの音作りの欄（ユニゾン・エフェクトを含む。新機能ツアー 0.15.0）</summary>
    public const string SynthSections = "synth.sections";

    /// <summary>シンセの「演奏を残す」「音を録る」「送る ▾」（新機能ツアー 0.15.0）</summary>
    public const string SynthCapture = "synth.capture";

    /// <summary>シーケンサーの「入力補助」の開閉つまみ（新機能ツアー 0.14.0）</summary>
    public const string SequencerAssist = "sequencer.assist";

    /// <summary>シーケンサーのトラック一覧（新機能ツアー 0.14.0）</summary>
    public const string SequencerTracks = "sequencer.tracks";

    /// <summary>シーケンサーの「＋トラック」</summary>
    public const string SequencerAddTrack = "sequencer.addTrack";

    /// <summary>シーケンサーのピアノロール</summary>
    public const string SequencerPianoRoll = "sequencer.pianoRoll";

    /// <summary>シーケンサーの「チャンネルラック」</summary>
    public const string SequencerChannelRack = "sequencer.channelRack";

    /// <summary>シーケンサーの「ミキサー」の切り替え</summary>
    public const string SequencerMixer = "sequencer.mixer";
    /// <summary>シーケンサー：アレンジ画面への切り替え（Issue #160）</summary>
    public const string SequencerArrange = "sequencer.arrange";

    /// <summary>シーケンサー：「マーカー ▾」（マーカーへの移動。Issue #163）</summary>
    public const string SequencerMarkers = "sequencer.markers";

    /// <summary>シーケンサーの「ファイル ▾」（音声に書き出し…を含むまとめボタン）</summary>
    public const string SequencerExport = "sequencer.export";

    /// <summary>録音の「⏺ 録音」</summary>
    public const string RecorderRecord = "recorder.record";

    /// <summary>録音一覧の「MP3 に変換」（機能を探す、Issue #191）</summary>
    public const string RecorderConvert = "recorder.convert";

    /// <summary>録音のエフェクトチェーン</summary>
    public const string RecorderEffects = "recorder.effects";

    /// <summary>録音のレベルメーター（L・R の帯と数字、入力の判定）</summary>
    public const string RecorderMeter = "recorder.meter";

    /// <summary>録音の「録音一覧」の枠（空のときの案内を含む、Issue #190）</summary>
    public const string RecorderRecordings = "recorder.recordings";

    /// <summary>サンプラーのパッド</summary>
    public const string SamplerPads = "sampler.pads";

    /// <summary>オーディオ編集の「開く…」</summary>
    public const string AudioEditOpen = "audioedit.open";

    /// <summary>素材ブラウザの検索</summary>
    public const string BrowserSearch = "browser.search";
}
