namespace MusicSoftware.Player.Playback;

/// <summary>イコライザーのプリセット（10バンドのゲイン dB）。</summary>
public static class EqualizerPresets
{
    /// <summary>フラット（すべて 0dB）の名前</summary>
    public const string Flat = "フラット";

    /// <summary>手動で調整したときの表示名</summary>
    public const string Custom = "カスタム";

    private static readonly Dictionary<string, float[]> Presets = new()
    {
        [Flat] = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        ["ロック"] = [5, 4, 3, 1, -1, -1, 1, 3, 4, 5],
        ["ポップ"] = [-1, 1, 3, 4, 4, 3, 1, 0, -1, -1],
        ["ジャズ"] = [3, 2, 1, 2, -1, -1, 0, 1, 2, 3],
        ["クラシック"] = [4, 3, 2, 1, -1, -1, 0, 2, 3, 4],
        ["ダンス"] = [6, 5, 2, 0, 0, -2, -2, 0, 3, 4],
        ["低音強調"] = [7, 6, 5, 3, 1, 0, 0, 0, 0, 0],
        ["高音強調"] = [0, 0, 0, 0, 0, 1, 3, 5, 6, 7],
        ["ボーカル"] = [-2, -2, -1, 1, 4, 4, 3, 1, 0, -1],
    };

    /// <summary>プリセット名の一覧（表示順）</summary>
    public static IReadOnlyList<string> Names { get; } = Presets.Keys.ToList();

    /// <summary>プリセットのゲインを取得する（呼び出し側で変更してよい新しい配列）。</summary>
    /// <returns>見つからなければ false</returns>
    public static bool TryGet(string? name, out float[] gains)
    {
        if (name is not null && Presets.TryGetValue(name, out float[]? found))
        {
            gains = (float[])found.Clone();
            return true;
        }

        gains = new float[EqualizerSampleProvider.BandCount];
        return false;
    }
}
