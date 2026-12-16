namespace MusicSoftware.Sequencer.Model;

/// <summary>
/// 曲の中の目印（マーカー。Issue #163）。「Aメロ」「サビ」など、位置に名前を付けて、ルーラーに出したり再生位置を飛ばしたりする。
/// 編集の対象を参照で区別するためクラスにしている。
/// </summary>
public sealed class SongMarker
{
    /// <summary>名前の最大の文字数</summary>
    public const int MaxNameLength = 40;

    /// <summary>空のマーカーを作る（JSON 読み込み用）。</summary>
    public SongMarker()
    {
    }

    /// <summary>値を指定して作る。</summary>
    /// <param name="tick">位置（ティック、0 以上）</param>
    /// <param name="name">名前</param>
    public SongMarker(long tick, string name)
    {
        Tick = tick;
        Name = name;
    }

    /// <summary>位置（ティック、0 以上。画面からは小節の頭に置く）</summary>
    public long Tick { get; set; }

    /// <summary>名前（空でない、<see cref="MaxNameLength"/> 文字まで）</summary>
    public string Name { get; set; } = "";

    /// <summary>複製する。</summary>
    public SongMarker Clone() => new(Tick, Name);

    /// <summary>名前を直す（前後の空白を取り、長すぎる分を切る）。空なら null。</summary>
    public static string? CleanName(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength] : trimmed;
    }
}
