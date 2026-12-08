using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Accompaniment;

/// <summary>自動伴奏の演奏者（パート）。</summary>
public enum SessionPart
{
    /// <summary>ドラム</summary>
    Drums,

    /// <summary>ベース</summary>
    Bass,

    /// <summary>鍵盤</summary>
    Keys,

    /// <summary>シンセ</summary>
    Synth,
}

/// <summary>自動伴奏のジャンル。</summary>
public enum AccompanimentGenre
{
    /// <summary>ポップ</summary>
    Pop,

    /// <summary>ロック</summary>
    Rock,

    /// <summary>バラード</summary>
    Ballad,

    /// <summary>ファンク</summary>
    Funk,

    /// <summary>EDM</summary>
    Edm,
}

/// <summary>自動伴奏の選択肢（演奏者・ジャンル・スタイル）と、トラックの初期値。</summary>
public static class AccompanimentCatalog
{
    /// <summary>スタイルの数（どの演奏者も 3 つ）</summary>
    public const int StyleCount = 3;

    /// <summary>演奏者の選択肢</summary>
    public static IReadOnlyList<KeyValuePair<SessionPart, string>> Parts { get; } = new[]
    {
        new KeyValuePair<SessionPart, string>(SessionPart.Drums, "ドラム"),
        new KeyValuePair<SessionPart, string>(SessionPart.Bass, "ベース"),
        new KeyValuePair<SessionPart, string>(SessionPart.Keys, "鍵盤"),
        new KeyValuePair<SessionPart, string>(SessionPart.Synth, "シンセ"),
    };

    /// <summary>ジャンルの選択肢</summary>
    public static IReadOnlyList<KeyValuePair<AccompanimentGenre, string>> Genres { get; } = new[]
    {
        new KeyValuePair<AccompanimentGenre, string>(AccompanimentGenre.Pop, "ポップ"),
        new KeyValuePair<AccompanimentGenre, string>(AccompanimentGenre.Rock, "ロック"),
        new KeyValuePair<AccompanimentGenre, string>(AccompanimentGenre.Ballad, "バラード"),
        new KeyValuePair<AccompanimentGenre, string>(AccompanimentGenre.Funk, "ファンク"),
        new KeyValuePair<AccompanimentGenre, string>(AccompanimentGenre.Edm, "EDM"),
    };

    /// <summary>演奏者ごとのスタイルの名前（StyleCount 個）。</summary>
    public static IReadOnlyList<string> Styles(SessionPart part) => part switch
    {
        SessionPart.Drums => new[] { "基本のビート", "ハーフタイム", "4つ打ち" },
        SessionPart.Bass => new[] { "ルート弾き", "ルートと5度", "動きのあるライン" },
        SessionPart.Keys => new[] { "白玉（のばす）", "刻み", "アルペジオ" },
        _ => new[] { "パッド", "リズミカルなコード", "シンセベース（808風）" },
    };

    /// <summary>演奏者の名前。</summary>
    public static string PartName(SessionPart part) => Parts.First(p => p.Key == part).Value;

    /// <summary>ジャンルの名前。</summary>
    public static string GenreName(AccompanimentGenre genre) => Genres.First(g => g.Key == genre).Value;

    /// <summary>新しいトラックの音色（シンセの組み込みプリセット名。ドラムは内蔵キットのスタンダード）。</summary>
    public static string? DefaultPreset(SessionPart part, int style) => part switch
    {
        SessionPart.Drums => DrumLibrary.DefaultKitPreset,
        SessionPart.Bass => "シンセベース",
        SessionPart.Keys => style == 2 ? "プラック" : "オルガン",
        _ => style == 2 ? "シンセベース" : style == 1 ? "シンセブラス" : "パッド",
    };

    /// <summary>新しいトラックの名前（例「伴奏：ベース（ロック）」）。</summary>
    public static string TrackName(AccompanimentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return $"伴奏：{PartName(settings.Part)}（{GenreName(settings.Genre)}）";
    }

    /// <summary>範囲外の値を直した設定を返す（元は変えない）。</summary>
    public static AccompanimentSettings Normalize(AccompanimentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AccompanimentSettings copy = settings.Clone();
        if (!Enum.IsDefined(copy.Part))
        {
            copy.Part = SessionPart.Drums;
        }

        if (!Enum.IsDefined(copy.Genre))
        {
            copy.Genre = AccompanimentGenre.Pop;
        }

        copy.Style = Math.Clamp(copy.Style, 0, StyleCount - 1);
        copy.Intensity = double.IsFinite(copy.Intensity) ? Math.Clamp(copy.Intensity, 0, 1) : 0.5;
        copy.Loudness = double.IsFinite(copy.Loudness) ? Math.Clamp(copy.Loudness, 0, 1) : 0.5;
        return copy;
    }
}
