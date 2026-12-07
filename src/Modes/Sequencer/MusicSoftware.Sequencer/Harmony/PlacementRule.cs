using MusicSoftware.Audio.Music;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>ピアノロールで手でノートを置ける段の制限。</summary>
public enum PlacementLimit
{
    /// <summary>制限なし</summary>
    None,

    /// <summary>キーのスケールの音だけ</summary>
    Scale,

    /// <summary>選んだコードの構成音だけ</summary>
    ChordTones,
}

/// <summary>置ける音の判定。</summary>
public static class PlacementRule
{
    /// <summary>選べる制限（画面の表示名つき）</summary>
    public static IReadOnlyList<KeyValuePair<PlacementLimit, string>> Choices { get; } = new[]
    {
        new KeyValuePair<PlacementLimit, string>(PlacementLimit.None, "制限なし"),
        new KeyValuePair<PlacementLimit, string>(PlacementLimit.Scale, "スケールの音"),
        new KeyValuePair<PlacementLimit, string>(PlacementLimit.ChordTones, "コードの構成音"),
    };

    /// <summary>
    /// その音を置けるか。コードの構成音に制限していてもコードが読めない（null）ときは制限しない。
    /// 分数コードのベース音も構成音に含める。
    /// </summary>
    public static bool IsAllowed(int note, PlacementLimit limit, int keyRoot, ScaleType scale, ChordSymbol? chord)
    {
        switch (limit)
        {
            case PlacementLimit.Scale:
                return Scales.Contains(note, keyRoot, scale);
            case PlacementLimit.ChordTones when chord is not null:
                int pc = Scales.Mod12(note);
                return chord.PitchClasses.Contains(pc) || chord.Bass == pc;
            default:
                return true;
        }
    }
}
