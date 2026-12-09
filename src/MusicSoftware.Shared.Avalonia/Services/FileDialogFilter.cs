namespace MusicSoftware.Shared.Avalonia.Services;

/// <summary>ファイルの種類の絞り込み 1 つ分（名前と「*.mp3」のような型）。</summary>
/// <param name="Name">表示名</param>
/// <param name="Patterns">型の一覧</param>
public sealed record FileDialogFilter(string Name, IReadOnlyList<string> Patterns)
{
    /// <summary>
    /// WPF と同じ書き方（"音声ファイル|*.mp3;*.wav|すべて|*.*"）の絞り込みを分ける。
    /// 名前と型が組になっていない最後の 1 つ、型が空の組は使わない。null・空なら絞り込みなし（空の一覧）。
    /// </summary>
    public static IReadOnlyList<FileDialogFilter> Parse(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return Array.Empty<FileDialogFilter>();
        }

        string[] parts = filter.Split('|');
        var result = new List<FileDialogFilter>();
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            string[] patterns = parts[i + 1]
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (patterns.Length > 0)
            {
                result.Add(new FileDialogFilter(parts[i].Trim(), patterns));
            }
        }

        return result;
    }

    /// <summary>保存のとき付ける拡張子（最初の絞り込みの最初の型が「*.wav」なら "wav"）。決められなければ null。</summary>
    public static string? DefaultExtension(IReadOnlyList<FileDialogFilter> filters)
    {
        if (filters.Count == 0)
        {
            return null;
        }

        string pattern = filters[0].Patterns[0];
        return pattern.StartsWith("*.", StringComparison.Ordinal) && pattern.Length > 2 && pattern.IndexOf('*', 2) < 0
            ? pattern[2..]
            : null;
    }
}
