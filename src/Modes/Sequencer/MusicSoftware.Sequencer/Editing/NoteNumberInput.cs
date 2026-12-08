using System.Globalization;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Editing;

/// <summary>
/// ノート番号での入力を読んだ結果。<see cref="Steps"/> は置く順の並びで、1つが1グリッド分（空なら休み）。
/// </summary>
/// <param name="Steps">グリッドごとのノート番号（和音は複数、休みは空）</param>
/// <param name="Error">読めなかったときのメッセージ（読めたら null）</param>
public sealed record NoteNumberParseResult(IReadOnlyList<IReadOnlyList<int>> Steps, string? Error)
{
    /// <summary>読めたか</summary>
    public bool IsValid => Error is null;
}

/// <summary>
/// MIDI ノート番号（0～127、C4＝60）を並べた文字を読んで、ノートにする。
/// 「60 62 64」は1グリッドずつ順に、「60+64+67」は同じ位置に和音で、「-」は休み。区切りは空白か「,」「、」。
/// </summary>
public static class NoteNumberInput
{
    private static readonly char[] Separators = { ' ', '\t', '\r', '\n', ',', '、', '　' };

    /// <summary>文字を読む。1つでも読めない番号があれば、何も置かない結果（Error 付き）を返す。</summary>
    public static NoteNumberParseResult Parse(string? text)
    {
        string[] tokens = (text ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return Fail("ノート番号を入力してください（例 60 62 64、和音は 60+64+67）。");
        }

        var steps = new List<IReadOnlyList<int>>(tokens.Length);
        var errors = new List<string>();
        foreach (string token in tokens)
        {
            if (token == "-")
            {
                steps.Add(Array.Empty<int>());
                continue;
            }

            var chord = new List<int>();
            foreach (string part in token.Split('+'))
            {
                if (TryReadNumber(part, out int note))
                {
                    if (!chord.Contains(note))
                    {
                        chord.Add(note);
                    }
                }
                else
                {
                    errors.Add(token);
                    break;
                }
            }

            steps.Add(chord);
        }

        if (errors.Count > 0)
        {
            return Fail("読めない番号：" + string.Join("、", errors) + "（0～127 の数字で入力）");
        }

        if (steps.All(s => s.Count == 0))
        {
            return Fail("休み（-）だけでは置く音がありません。");
        }

        return new NoteNumberParseResult(steps, null);
    }

    /// <summary>
    /// 読んだ結果をノートにする。<paramref name="startTick"/> から <paramref name="stepTicks"/> ずつ進めて置く。
    /// </summary>
    /// <param name="steps">置く並び（<see cref="NoteNumberParseResult.Steps"/>）</param>
    /// <param name="startTick">最初の位置</param>
    /// <param name="stepTicks">1つ分の長さ（グリッドの長さ）</param>
    /// <param name="velocity">強さ（1～127）</param>
    public static IReadOnlyList<NoteEvent> CreateNotes(IReadOnlyList<IReadOnlyList<int>> steps, long startTick, long stepTicks, int velocity)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentOutOfRangeException.ThrowIfNegative(startTick);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepTicks);
        int v = Math.Clamp(velocity, 1, 127);
        var notes = new List<NoteEvent>();
        for (int i = 0; i < steps.Count; i++)
        {
            long tick = startTick + (i * stepTicks);
            foreach (int note in steps[i])
            {
                notes.Add(new NoteEvent(tick, stepTicks, note, v));
            }
        }

        return notes;
    }

    // 0～127 の整数だけを受け付ける（全角数字も半角と同じに読む）
    private static bool TryReadNumber(string text, out int note)
    {
        string normalized = text.Normalize(System.Text.NormalizationForm.FormKC);
        return int.TryParse(normalized, NumberStyles.None, CultureInfo.InvariantCulture, out note) && note is >= 0 and <= 127;
    }

    private static NoteNumberParseResult Fail(string message) => new(Array.Empty<IReadOnlyList<int>>(), message);
}
