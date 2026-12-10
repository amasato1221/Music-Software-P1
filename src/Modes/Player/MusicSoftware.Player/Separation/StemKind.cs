namespace MusicSoftware.Player.Separation;

/// <summary>
/// 分離するパート。並びは HTDemucs の出力の順（ドラム・ベース・その他・ボーカル）。
/// 6パート版（htdemucs_6s）はそのあとにギター・ピアノが続く。
/// </summary>
public enum StemKind
{
    /// <summary>ドラム</summary>
    Drums = 0,

    /// <summary>ベース</summary>
    Bass = 1,

    /// <summary>その他（4パート版はギター・ピアノ・シンセなど、6パート版はギター・ピアノ以外）</summary>
    Other = 2,

    /// <summary>ボーカル</summary>
    Vocals = 3,

    /// <summary>ギター（6パート版だけ）</summary>
    Guitar = 4,

    /// <summary>ピアノ（6パート版だけ）</summary>
    Piano = 5,
}

/// <summary>パートの名前とファイル名。</summary>
public static class StemKinds
{
    /// <summary>4パート版のモデルの出力の順に並べたパート</summary>
    public static IReadOnlyList<StemKind> All { get; } = [StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals];

    /// <summary>6パート版のモデルの出力の順に並べたパート（4パート版のあとにギター・ピアノ）。分離済みのフォルダを探すときもこの順。</summary>
    public static IReadOnlyList<StemKind> Six { get; } = [StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano];

    /// <summary>画面に出す名前</summary>
    public static string DisplayName(StemKind kind) => kind switch
    {
        StemKind.Drums => "ドラム",
        StemKind.Bass => "ベース",
        StemKind.Other => "その他",
        StemKind.Vocals => "ボーカル",
        StemKind.Guitar => "ギター",
        StemKind.Piano => "ピアノ",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>保存するファイル名（drums.wav など。他のソフトでも分かる英語名）</summary>
    public static string FileName(StemKind kind) => kind switch
    {
        StemKind.Drums => "drums.wav",
        StemKind.Bass => "bass.wav",
        StemKind.Other => "other.wav",
        StemKind.Vocals => "vocals.wav",
        StemKind.Guitar => "guitar.wav",
        StemKind.Piano => "piano.wav",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
