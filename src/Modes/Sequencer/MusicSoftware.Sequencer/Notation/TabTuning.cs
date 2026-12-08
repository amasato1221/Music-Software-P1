using System.Globalization;
using System.Text;

namespace MusicSoftware.Sequencer.Notation;

/// <summary>弦楽器のチューニング（開放弦の音。1弦＝いちばん高い弦から順）。</summary>
/// <param name="Name">表示名</param>
/// <param name="OpenNotes">開放弦のノート番号（1弦から順）</param>
public sealed record TabTuning(string Name, IReadOnlyList<int> OpenNotes)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>チューニングのプリセットと、音名の読み書き。</summary>
public static class TabTunings
{
    /// <summary>弦の数の下限</summary>
    public const int MinStrings = 4;

    /// <summary>弦の数の上限</summary>
    public const int MaxStrings = 8;

    /// <summary>プリセットにないチューニングの名前</summary>
    public const string CustomName = "カスタム";

    private static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    /// <summary>ギター標準（E A D G B E）</summary>
    public static TabTuning GuitarStandard { get; } = new("ギター 標準", new[] { 64, 59, 55, 50, 45, 40 });

    /// <summary>すべてのプリセット（画面の選択肢の順）</summary>
    public static IReadOnlyList<TabTuning> Presets { get; } = new[]
    {
        GuitarStandard,
        new TabTuning("ギター Drop D", new[] { 64, 59, 55, 50, 45, 38 }),
        new TabTuning("ギター 半音下げ", new[] { 63, 58, 54, 49, 44, 39 }),
        new TabTuning("ギター DADGAD", new[] { 62, 57, 55, 50, 45, 38 }),
        new TabTuning("ギター オープンG", new[] { 62, 59, 55, 50, 43, 38 }),
        new TabTuning("7弦ギター", new[] { 64, 59, 55, 50, 45, 40, 35 }),
        new TabTuning("8弦ギター", new[] { 64, 59, 55, 50, 45, 40, 35, 30 }),
        new TabTuning("ベース 4弦", new[] { 43, 38, 33, 28 }),
        new TabTuning("ベース 5弦", new[] { 43, 38, 33, 28, 23 }),
        new TabTuning("ベース 6弦", new[] { 48, 43, 38, 33, 28, 23 }),
        new TabTuning("ウクレレ", new[] { 69, 64, 60, 67 }),
    };

    /// <summary>名前からプリセットを探す。見つからなければ null。</summary>
    public static TabTuning? Find(string? name) => Presets.FirstOrDefault(p => p.Name == name);

    /// <summary>開放弦の並びが同じプリセットを探す。見つからなければ null。</summary>
    public static TabTuning? FindByNotes(IReadOnlyList<int> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return Presets.FirstOrDefault(p => p.OpenNotes.SequenceEqual(notes));
    }

    /// <summary>チューニングとして使える並びか（4～8本、各音が 0～127）。</summary>
    public static bool IsValid(IReadOnlyList<int>? notes) =>
        notes is not null && notes.Count >= MinStrings && notes.Count <= MaxStrings && notes.All(n => n is >= 0 and <= 127);

    /// <summary>ノート番号を音名にする（例 64 → "E4"）。</summary>
    public static string ToNoteName(int note) => Names[((note % 12) + 12) % 12] + ((note / 12) - 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>チューニングを文字にする（1弦から空白区切り。例 "E4 B3 G3 D3 A2 E2"）。</summary>
    public static string Format(IReadOnlyList<int> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return string.Join(" ", notes.Select(ToNoteName));
    }

    /// <summary>
    /// 音名を読み取る（例 "E4"、"C#3"、"Bb2"、"B♭2"、"F＃3"）。読めなければ null。
    /// オクターブは -1～9、結果は 0～127。
    /// </summary>
    public static int? ParseNoteName(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string s = text.Trim().Normalize(NormalizationForm.FormKC).Replace('♯', '#').Replace('♭', 'b');
        int pc = char.ToUpperInvariant(s[0]) switch
        {
            'C' => 0,
            'D' => 2,
            'E' => 4,
            'F' => 5,
            'G' => 7,
            'A' => 9,
            'B' => 11,
            _ => -1,
        };
        if (pc < 0)
        {
            return null;
        }

        int index = 1;
        if (index < s.Length && s[index] == '#')
        {
            pc++;
            index++;
        }
        else if (index < s.Length && s[index] == 'b')
        {
            pc--;
            index++;
        }

        if (!int.TryParse(s.AsSpan(index), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int octave) || octave is < -1 or > 9)
        {
            return null;
        }

        int note = ((octave + 1) * 12) + pc;
        return note is >= 0 and <= 127 ? note : null;
    }

    /// <summary>空白区切りの音名の並びを読み取る。4～8本で、すべて読めたときだけ返す。</summary>
    public static IReadOnlyList<int>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var notes = new List<int>();
        foreach (string token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (ParseNoteName(token) is not int note)
            {
                return null;
            }

            notes.Add(note);
        }

        return IsValid(notes) ? notes : null;
    }
}
