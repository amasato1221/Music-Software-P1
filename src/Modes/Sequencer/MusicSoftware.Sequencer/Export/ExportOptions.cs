namespace MusicSoftware.Sequencer.Export;

/// <summary>書き出す形式。</summary>
public enum AudioFormat
{
    /// <summary>WAV 16bit</summary>
    Wav16,

    /// <summary>WAV 24bit</summary>
    Wav24,

    /// <summary>WAV 32bit 浮動小数</summary>
    Wav32Float,

    /// <summary>AIFF 16bit</summary>
    Aiff16,

    /// <summary>AIFF 24bit</summary>
    Aiff24,

    /// <summary>MP3（Windows の Media Foundation を使う）</summary>
    Mp3,
}

/// <summary>書き出す範囲。</summary>
public enum ExportScope
{
    /// <summary>ミックス全体を1つのファイルに</summary>
    Mix,

    /// <summary>トラックごとに1ファイル（ステム）</summary>
    Stems,
}

/// <summary>マスタリング補助の音の傾向（キャラクター）。</summary>
public enum MasteringCharacter
{
    /// <summary>バランス（くせの少ない仕上がり）</summary>
    Balanced,

    /// <summary>クリア（高域を明るく、低域をすっきり）</summary>
    Clear,

    /// <summary>ウォーム（低域を厚く、高域を柔らかく）</summary>
    Warm,

    /// <summary>パンチ（低域を厚く、圧縮を強めに）</summary>
    Punch,
}

/// <summary>マスタリング補助の設定。</summary>
/// <param name="Character">キャラクター</param>
/// <param name="Amount">かかり具合（0～1）。0 なら何も変えない</param>
/// <param name="TargetLufs">目標のラウドネス（LUFS）</param>
public sealed record MasteringOptions(MasteringCharacter Character, double Amount, double TargetLufs);

/// <summary>書き出しの設定。</summary>
/// <param name="Format">形式</param>
/// <param name="Mp3BitrateKbps">MP3 のビットレート（kbps）</param>
/// <param name="Dither">16bit に落とすときディザをかけるか</param>
/// <param name="Scope">範囲</param>
/// <param name="Mastering">マスタリング補助（null ならかけない。ステムにはかけない）</param>
public sealed record ExportOptions(AudioFormat Format, int Mp3BitrateKbps, bool Dither, ExportScope Scope, MasteringOptions? Mastering)
{
    /// <summary>中で音を作る周波数（音源・エフェクト・マスタリングはこの周波数で動く）</summary>
    public const int InternalSampleRate = 48000;

    /// <summary>選べる書き出しの周波数</summary>
    public static IReadOnlyList<int> SampleRates { get; } = new[] { 44100, 48000 };

    /// <summary>選べる余韻の長さ（秒）</summary>
    public static IReadOnlyList<double> TailChoices { get; } = new[] { 0d, 1d, 2d, 4d, 8d };

    /// <summary>時間の範囲（初期値は曲全体）</summary>
    public ExportRange Range { get; init; } = ExportRange.Whole;

    /// <summary>書き出すファイルの周波数（48000 以外は最後に変換する）</summary>
    public int SampleRate { get; init; } = InternalSampleRate;

    /// <summary>範囲の終わりの後に残す余韻（秒）</summary>
    public double TailSeconds { get; init; } = IO.WavExporter.TailSeconds;

    /// <summary>曲の情報（null なら書かない）</summary>
    public AudioTags? Tags { get; init; }

    /// <summary>画面に出す周波数の名前</summary>
    public static string SampleRateLabel(int rate) => rate switch
    {
        44100 => "44.1kHz（CD・配信向け）",
        48000 => "48kHz（動画向け）",
        _ => $"{rate / 1000.0:0.#}kHz",
    };

    /// <summary>画面に出す余韻の名前</summary>
    public static string TailLabel(double seconds) => seconds <= 0 ? "なし" : $"{seconds:0.#} 秒";

    /// <summary>画面に出す範囲の種類の名前</summary>
    public static string LabelOf(ExportRangeKind kind) => kind switch
    {
        ExportRangeKind.Loop => "ループ範囲",
        ExportRangeKind.Bars => "小節で指定",
        _ => "曲全体",
    };

    /// <summary>形式に合う拡張子（. 付き）</summary>
    public static string ExtensionOf(AudioFormat format) => format switch
    {
        AudioFormat.Aiff16 or AudioFormat.Aiff24 => ".aiff",
        AudioFormat.Mp3 => ".mp3",
        _ => ".wav",
    };

    /// <summary>形式のビット数（MP3 は変換前の 16bit、浮動小数は 32）</summary>
    public static int BitsOf(AudioFormat format) => format switch
    {
        AudioFormat.Wav24 or AudioFormat.Aiff24 => 24,
        AudioFormat.Wav32Float => 32,
        _ => 16,
    };

    /// <summary>ディザをかける形式か（16bit に落とす形式だけ）</summary>
    public static bool UsesDither(AudioFormat format) => BitsOf(format) == 16;

    /// <summary>「保存」ダイアログのフィルター</summary>
    public static string FilterOf(AudioFormat format) => format switch
    {
        AudioFormat.Aiff16 or AudioFormat.Aiff24 => "AIFF ファイル (*.aiff)|*.aiff",
        AudioFormat.Mp3 => "MP3 ファイル (*.mp3)|*.mp3",
        _ => "WAV ファイル (*.wav)|*.wav",
    };

    /// <summary>画面に出す形式の名前</summary>
    public static string LabelOf(AudioFormat format) => format switch
    {
        AudioFormat.Wav16 => "WAV 16bit",
        AudioFormat.Wav24 => "WAV 24bit",
        AudioFormat.Wav32Float => "WAV 32bit 浮動小数",
        AudioFormat.Aiff16 => "AIFF 16bit",
        AudioFormat.Aiff24 => "AIFF 24bit",
        _ => "MP3",
    };

    /// <summary>画面に出すキャラクターの名前</summary>
    public static string LabelOf(MasteringCharacter character) => character switch
    {
        MasteringCharacter.Clear => "クリア",
        MasteringCharacter.Warm => "ウォーム",
        MasteringCharacter.Punch => "パンチ",
        _ => "バランス",
    };
}
