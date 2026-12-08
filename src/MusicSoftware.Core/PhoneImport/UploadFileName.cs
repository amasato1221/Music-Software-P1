namespace MusicSoftware.Core.PhoneImport;

/// <summary>送られてきたファイル名の確認と整形。</summary>
public static class UploadFileName
{
    /// <summary>名前がないときに使う名前</summary>
    public const string DefaultBaseName = "スマホの録音";

    /// <summary>名前の最大文字数（拡張子を除く）</summary>
    public const int MaxBaseNameLength = 80;

    /// <summary>受け付ける拡張子</summary>
    public static IReadOnlyList<string> AllowedExtensions { get; } = new[] { ".m4a", ".wav", ".mp3", ".aac" };

    /// <summary>WAV へ変換してから渡す拡張子（録音一覧などが WAV と MP3 しか扱えないため）</summary>
    public static IReadOnlyList<string> ConvertExtensions { get; } = new[] { ".m4a", ".aac" };

    private static readonly char[] Invalid = Path.GetInvalidFileNameChars()
        .Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' })
        .Distinct()
        .ToArray();

    /// <summary>拡張子（小文字、ドット付き）を返す。なければ空文字。</summary>
    public static string GetExtension(string? fileName)
    {
        string name = StripDirectory(fileName ?? string.Empty);
        int dot = name.LastIndexOf('.');
        return dot <= 0 || dot == name.Length - 1 ? string.Empty : name[dot..].ToLowerInvariant();
    }

    /// <summary>受け付ける形式か。</summary>
    public static bool IsAllowed(string? fileName) => AllowedExtensions.Contains(GetExtension(fileName));

    /// <summary>WAV へ変換が必要な形式か。</summary>
    public static bool NeedsConversion(string? fileName) => ConvertExtensions.Contains(GetExtension(fileName));

    /// <summary>
    /// 保存に使える名前（拡張子なし）にする。フォルダ部分・使えない文字・前後の空白とドットを取り除き、長すぎれば切る。
    /// 何も残らなければ「スマホの録音」。
    /// </summary>
    public static string ToSafeBaseName(string? fileName)
    {
        string name = StripDirectory(fileName ?? string.Empty);
        string ext = GetExtension(name);
        if (ext.Length > 0)
        {
            name = name[..^ext.Length];
        }

        var chars = name.Select(c => Invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        string safe = new string(chars).Trim().Trim('.').Trim();
        if (safe.Length > MaxBaseNameLength)
        {
            safe = safe[..MaxBaseNameLength].TrimEnd();
        }

        return safe.Length == 0 || safe.All(c => c == '_') ? DefaultBaseName : safe;
    }

    private static string StripDirectory(string name)
    {
        int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        return slash >= 0 ? name[(slash + 1)..] : name;
    }
}
