namespace MusicSoftware.Player.Separation;

/// <summary>分離するパート。並びは HTDemucs の出力の順（ドラム・ベース・その他・ボーカル）。</summary>
public enum StemKind
{
    /// <summary>ドラム</summary>
    Drums = 0,

    /// <summary>ベース</summary>
    Bass = 1,

    /// <summary>その他（ギター・ピアノ・シンセなど）</summary>
    Other = 2,

    /// <summary>ボーカル</summary>
    Vocals = 3,
}

/// <summary>パートの名前とファイル名。</summary>
public static class StemKinds
{
    /// <summary>モデルの出力の順に並べたすべてのパート</summary>
    public static IReadOnlyList<StemKind> All { get; } = [StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals];

    /// <summary>画面に出す名前</summary>
    public static string DisplayName(StemKind kind) => kind switch
    {
        StemKind.Drums => "ドラム",
        StemKind.Bass => "ベース",
        StemKind.Other => "その他",
        StemKind.Vocals => "ボーカル",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>保存するファイル名（drums.wav など。他のソフトでも分かる英語名）</summary>
    public static string FileName(StemKind kind) => kind switch
    {
        StemKind.Drums => "drums.wav",
        StemKind.Bass => "bass.wav",
        StemKind.Other => "other.wav",
        StemKind.Vocals => "vocals.wav",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
