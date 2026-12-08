using System.Globalization;

namespace MusicSoftware.Core.Shortcuts;

/// <summary>MIDI コマンドのきっかけの種類</summary>
public enum MidiTriggerKind
{
    /// <summary>鍵盤・パッド（ノート）を押したとき</summary>
    Note,

    /// <summary>ボタン・つまみ（コントロールチェンジ）が 64 以上になったとき</summary>
    ControlChange,
}

/// <summary>
/// コマンドを動かす MIDI メッセージ。保存用の文字列は "Note:チャンネル:番号" または "CC:チャンネル:番号"。
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="Channel">チャンネル（0～15。表示は 1～16）</param>
/// <param name="Number">ノート番号またはコントロール番号（0～127）</param>
public sealed record MidiTrigger(MidiTriggerKind Kind, int Channel, int Number)
{
    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    /// <summary>保存用の文字列を読む。範囲外の値や形の違うものは読めない。</summary>
    /// <returns>読めた場合 true</returns>
    public static bool TryParse(string? text, out MidiTrigger trigger)
    {
        trigger = new MidiTrigger(MidiTriggerKind.Note, 0, 0);
        string[] parts = (text ?? string.Empty).Split(':');
        if (parts.Length != 3)
        {
            return false;
        }

        MidiTriggerKind kind;
        switch (parts[0])
        {
            case "Note":
                kind = MidiTriggerKind.Note;
                break;
            case "CC":
                kind = MidiTriggerKind.ControlChange;
                break;
            default:
                return false;
        }

        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int channel) || channel > 15
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number > 127)
        {
            return false;
        }

        trigger = new MidiTrigger(kind, channel, number);
        return true;
    }

    /// <summary>画面に出す表記（"ノート C4（ch1）"、"CC 20（ch1）"）。ノート 60 を C4 とする。</summary>
    public string DisplayText => Kind == MidiTriggerKind.Note
        ? $"ノート {NoteNames[Number % 12]}{(Number / 12) - 1}（ch{Channel + 1}）"
        : $"CC {Number}（ch{Channel + 1}）";

    /// <summary>保存用の文字列。</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{(Kind == MidiTriggerKind.Note ? "Note" : "CC")}:{Channel}:{Number}");
}
