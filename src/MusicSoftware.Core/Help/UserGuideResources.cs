using System.Reflection;
using MusicSoftware.Core.Logging;

namespace MusicSoftware.Core.Help;

/// <summary>
/// アプリに埋め込んだ使い方の手引き（docs/使い方/*.md）を読む。
/// csproj で LogicalName を「UserGuide/ファイル名」にして埋め込む（WPF 版・Mac 版で共通）。
/// </summary>
public static class UserGuideResources
{
    /// <summary>埋め込んだリソース名の頭</summary>
    public const string Prefix = "UserGuide/";

    /// <summary>名前の順に中身を読む。読めないものはログに残して飛ばす。</summary>
    public static IReadOnlyList<string> Read(Assembly assembly, IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(logger);
        var result = new List<string>();
        foreach (string name in assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            try
            {
                using Stream? stream = assembly.GetManifestResourceStream(name);
                if (stream is not null)
                {
                    using var reader = new StreamReader(stream);
                    result.Add(reader.ReadToEnd());
                }
            }
            catch (Exception ex) when (ex is IOException or FileLoadException or BadImageFormatException)
            {
                logger.Warn($"使い方の手引きを読めませんでした：{name}", ex);
            }
        }

        return result;
    }
}
