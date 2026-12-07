namespace MusicSoftware.Core.Util;

/// <summary>バージョン番号の表示用文字列を作る。</summary>
public static class VersionFormatter
{
    /// <summary>
    /// 「メジャー.マイナー.パッチ」の形にする。情報版数（"0.1.0+abc123" など）の "+" 以降は除く。
    /// どちらもない場合は "0.0.0"。
    /// </summary>
    public static string Format(string? informationalVersion, Version? assemblyVersion)
    {
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            int plus = informationalVersion.IndexOf('+');
            return plus >= 0 ? informationalVersion[..plus] : informationalVersion;
        }

        if (assemblyVersion is not null)
        {
            return $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{Math.Max(assemblyVersion.Build, 0)}";
        }

        return "0.0.0";
    }
}
