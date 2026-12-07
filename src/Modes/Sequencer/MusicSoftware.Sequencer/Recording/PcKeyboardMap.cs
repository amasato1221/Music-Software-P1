namespace MusicSoftware.Sequencer.Recording;

/// <summary>PC キーボードで演奏するときのキーの割り当て（A～L 列＝白鍵、W/E/T/Y/U/O/P＝黒鍵）。</summary>
public static class PcKeyboardMap
{
    private static readonly Dictionary<string, int> Offsets = new(StringComparer.Ordinal)
    {
        ["A"] = 0,
        ["W"] = 1,
        ["S"] = 2,
        ["E"] = 3,
        ["D"] = 4,
        ["F"] = 5,
        ["T"] = 6,
        ["G"] = 7,
        ["Y"] = 8,
        ["H"] = 9,
        ["U"] = 10,
        ["J"] = 11,
        ["K"] = 12,
        ["O"] = 13,
        ["L"] = 14,
        ["P"] = 15,
    };

    /// <summary>キー名から、基準の音（C）からの半音数を返す。割り当てがなければ null。</summary>
    public static int? GetOffset(string key) => Offsets.TryGetValue(key, out int offset) ? offset : null;
}
