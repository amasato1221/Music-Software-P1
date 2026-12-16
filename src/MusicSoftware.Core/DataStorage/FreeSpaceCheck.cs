using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.DataStorage;

/// <summary>保存先のドライブの空き容量を調べる（テストで差し替えられるようにする）。</summary>
public interface IFreeSpaceProbe
{
    /// <summary>その場所があるドライブの、使える空き容量（バイト）。分からなければ null。</summary>
    /// <param name="path">フォルダかファイルの場所（まだ無くてもよい）</param>
    long? FreeBytes(string path);
}

/// <summary>本物のドライブを調べる（<see cref="DriveFreeSpace"/>）。</summary>
public sealed class DriveFreeSpaceProbe : IFreeSpaceProbe
{
    /// <summary>1つだけの実体</summary>
    public static DriveFreeSpaceProbe Instance { get; } = new();

    private DriveFreeSpaceProbe()
    {
    }

    /// <inheritdoc />
    public long? FreeBytes(string path) => DriveFreeSpace.Of(path);
}

/// <summary>
/// 録音・書き出し・パート分離・取り込みを始める前の空き容量の確認（詳細設計書 2.30）。
/// 足りない「おそれ」があるときだけ尋ね、続けるかどうかは使う人が決める（見積もりは目安のため止めはしない）。
/// </summary>
public static class FreeSpaceCheck
{
    /// <summary>1 MB（バイト）</summary>
    public const long MB = 1024L * 1024;

    /// <summary>見積もりのほかに残しておく量。OS や一時ファイルが使う分（200 MB）。</summary>
    public const long Reserve = 200 * MB;

    /// <summary>長さが決まっていない録音の見積もりに使う長さ（10 分）。</summary>
    public const double UnknownLengthSeconds = 600;

    /// <summary>
    /// PCM（WAV）の音のバイト数を見積もる。長さが 0 以下・数でないときは 0。
    /// </summary>
    /// <param name="seconds">長さ（秒）</param>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="channels">チャンネル数</param>
    /// <param name="bytesPerSample">1 サンプルのバイト数（16bit なら 2、24bit なら 3、float なら 4）</param>
    public static long PcmBytes(double seconds, int sampleRate, int channels, int bytesPerSample)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytesPerSample);

        // NaN も「0 より大きい」に当てはまらないので 0 にする
        if (!(seconds > 0))
        {
            return 0;
        }

        double bytes = seconds * sampleRate * channels * bytesPerSample;
        return bytes >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(bytes);
    }

    /// <summary>
    /// 足りないおそれがあるか。空き容量が分からないとき（ネットワークのドライブなど）は足りるものとして扱う。
    /// </summary>
    /// <param name="free">空き容量（null は不明）</param>
    /// <param name="requiredBytes">使う量の見積もり</param>
    public static bool IsShort(long? free, long requiredBytes) =>
        free is long f && f < SafeAdd(Math.Max(0, requiredBytes), Reserve);

    /// <summary>足りないときに出す文。</summary>
    /// <param name="what">始めようとしていること（「録音」など）</param>
    /// <param name="requiredBytes">使う量の見積もり</param>
    /// <param name="free">空き容量</param>
    public static string Message(string what, long requiredBytes, long free) =>
        $"保存先のドライブの空き容量が足りないおそれがあります。\n\n"
        + $"{what}に使う量（目安）：{ByteSize.Format(Math.Max(0, requiredBytes))}\n"
        + $"空き容量：{ByteSize.Format(Math.Max(0, free))}\n\n"
        + "このまま始めると、途中で保存できなくなることがあります。"
        + "「設定 → データと容量…」で要らないファイルを消すか、保存先を変えてください。\n\n"
        + "このまま始めますか？";

    /// <summary>
    /// 始める前に確かめる。足りるか分からなければ何も出さずに true。足りないおそれがあれば尋ね、「はい」なら true。
    /// </summary>
    /// <param name="probe">空き容量の調べ方</param>
    /// <param name="dialogs">確認の窓</param>
    /// <param name="title">窓の題</param>
    /// <param name="what">始めようとしていること（「録音」など）</param>
    /// <param name="folder">保存先（フォルダかファイル）</param>
    /// <param name="requiredBytes">使う量の見積もり</param>
    /// <returns>始めてよければ true</returns>
    public static bool ConfirmEnough(IFreeSpaceProbe probe, IDialogService dialogs, string title, string what, string folder, long requiredBytes)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(dialogs);
        long? free = probe.FreeBytes(folder);
        return !IsShort(free, requiredBytes) || dialogs.Confirm(title, Message(what, requiredBytes, free!.Value));
    }

    /// <summary>あふれないように足す。</summary>
    internal static long SafeAdd(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;
}
