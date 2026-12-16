using System.Globalization;

namespace MusicSoftware.Core.DataStorage;

/// <summary>バイト数を読みやすい文（「512 バイト」「1.5 MB」）にする。</summary>
public static class ByteSize
{
    private static readonly string[] Units = { "KB", "MB", "GB", "TB" };

    /// <summary>
    /// 文にする。1024 未満はバイト、それより上は 1024 ごとに単位を上げて小数 1 桁で表す。負の値は 0 とみなす。
    /// </summary>
    /// <param name="bytes">バイト数</param>
    public static string Format(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{Math.Max(bytes, 0)} バイト";
        }

        double value = bytes / 1024.0;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString("0.0", CultureInfo.InvariantCulture) + " " + Units[unit];
    }
}
