using MusicSoftware.Audio.Music;

namespace MusicSoftware.Player.Chords;

/// <summary>
/// コード判定に使う候補（共通部品 ChordTypes のうち、音から見分けやすいもの）を作る。
/// 種類が多すぎると似たコード（9th や 6th など）と取り違えやすくなるため、よく使う8種類に絞る。
/// </summary>
public static class ChordVocabulary
{
    /// <summary>判定に使う種類（単純なものほど先。同点なら先の種類を選ぶ）</summary>
    public static IReadOnlyList<ChordType> Types { get; } =
    [
        ChordTypes.Major,
        ChordTypes.Minor,
        ChordTypes.Seventh,
        ChordTypes.MinorSeventh,
        ChordTypes.MajorSeventh,
        ChordTypes.Sus4,
        ChordTypes.Diminished,
        ChordTypes.Augmented,
    ];

    /// <summary>12の根音 × 種類 の候補を作る。Source には ChordSymbol を入れる。</summary>
    public static IReadOnlyList<ChordCandidate> Build(IReadOnlyList<ChordType>? types = null)
    {
        var list = new List<ChordCandidate>();
        foreach (ChordType type in types ?? Types)
        {
            for (int root = 0; root < 12; root++)
            {
                var symbol = new ChordSymbol(root, type);
                list.Add(new ChordCandidate(symbol.Name, root, symbol.PitchClasses, symbol));
            }
        }

        return list;
    }

    /// <summary>表示名を作る。キーを変えているときはその分だけ移調する。</summary>
    /// <param name="candidate">コード（null はコードなし）</param>
    /// <param name="semitones">移調する半音の数</param>
    public static string DisplayName(ChordCandidate? candidate, int semitones)
    {
        if (candidate is null)
        {
            return "N.C.";
        }

        if (semitones == 0 || candidate.Source is not ChordSymbol symbol)
        {
            return candidate.Name;
        }

        return new ChordSymbol(symbol.Root + semitones, symbol.Type).Name;
    }
}
