namespace MusicSoftware.Sequencer.Export;

/// <summary>書き出すファイルに書き込む曲の情報（タグ。Issue #179）。</summary>
/// <param name="Title">曲名（空なら書かない）</param>
/// <param name="Artist">作者名（空なら書かない）</param>
public sealed record AudioTags(string? Title, string? Artist)
{
    /// <summary>何も書かないか（曲名も作者名も空）</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Artist);

    /// <summary>
    /// ステム用の情報にする。曲名があれば「曲名（トラック名）」、なければ曲名は書かない。作者名はそのまま。
    /// </summary>
    public AudioTags ForStem(string trackName) =>
        this with { Title = string.IsNullOrWhiteSpace(Title) ? null : $"{Title.Trim()}（{trackName}）" };
}

/// <summary>
/// 曲の情報を TagLib# で書き込む。MP3・AIFF は ID3v2、WAV は RIFF の INFO と ID3v2 の両方に書く
/// （Windows のエクスプローラーは INFO を、多くの再生ソフトは ID3v2 を読むため）。
/// </summary>
public static class AudioTagWriter
{
    /// <summary>書き込む。何も書かないときは触らない。</summary>
    /// <param name="path">ファイル（拡張子で形式を決める）</param>
    /// <param name="tags">曲の情報（null なら書かない）</param>
    /// <returns>書き込めたら true、書き込まなかった・読めない形式なら false</returns>
    public static bool Write(string path, AudioTags? tags)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (tags is null || tags.IsEmpty)
        {
            return false;
        }

        try
        {
            using TagLib.File file = TagLib.File.Create(path);
            foreach (TagLib.TagTypes type in TypesFor(Path.GetExtension(path)))
            {
                TagLib.Tag tag = file.GetTag(type, true);
                Apply(tag, tags);
            }

            file.Save();
            return true;
        }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            return false;
        }
    }

    /// <summary>拡張子ごとに書くタグの種類。</summary>
    internal static IReadOnlyList<TagLib.TagTypes> TypesFor(string extension) =>
        string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase)
            ? new[] { TagLib.TagTypes.RiffInfo, TagLib.TagTypes.Id3v2 }
            : new[] { TagLib.TagTypes.Id3v2 };

    private static void Apply(TagLib.Tag tag, AudioTags tags)
    {
        if (!string.IsNullOrWhiteSpace(tags.Title))
        {
            tag.Title = tags.Title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(tags.Artist))
        {
            tag.Performers = new[] { tags.Artist.Trim() };
        }
    }
}
