using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Avalonia.Converters;

/// <summary>
/// プレイヤーの画面で使う値の変換（WPF 版の DataTrigger・変換器の代わり）。
/// </summary>
public static class PlayerConverters
{
    /// <summary>画像を表示するときの横幅（ピクセル。WPF 版の DecodePixelWidth と同じ）</summary>
    public const int CoverDecodeWidth = 300;

    /// <summary>再生中なら「⏸」、止まっていれば「▶」（再生／一時停止ボタンの表示）</summary>
    public static FuncValueConverter<bool, string> PlayPauseIcon { get; } = new(playing => playing ? "⏸" : "▶");

    /// <summary>再生中なら「一時停止」、止まっていれば「再生」（再生／一時停止ボタンの読み上げ用の名前。表示の記号と対になる）</summary>
    public static FuncValueConverter<bool, string> PlayPauseName { get; } = new(playing => playing ? "一時停止" : "再生");

    /// <summary>パート分離の再生ボタンの表示</summary>
    public static FuncValueConverter<bool, string> StemPlayPauseText { get; } = new(playing => playing ? "⏸ 一時停止" : "▶ 再生");

    /// <summary>取り込む形式を表示名にする。</summary>
    public static FuncValueConverter<DownloadFormat, string> FormatName { get; } = new(format => format.DisplayName());

    /// <summary>画像のデータ（byte[]）を画面に表示できる画像にする。</summary>
    public static FuncValueConverter<byte[]?, Bitmap?> ImageBytes { get; } = new(DecodeImage);

    /// <summary>
    /// 画像のデータを読む。データがない・空・画像として読めないときは null（表紙の代わりに「♪」を出す）。
    /// </summary>
    public static Bitmap? DecodeImage(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            return Bitmap.DecodeToWidth(stream, CoverDecodeWidth);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>分単位の数を「n分」にする（スリープタイマーのボタン）。</summary>
    public static FuncValueConverter<int, string> MinutesText { get; } = new(Minutes);

    /// <summary>分単位の数を「n分」にする。</summary>
    public static string Minutes(int minutes) => string.Format(CultureInfo.CurrentCulture, "{0}分", minutes);

    /// <summary>イコライザーの増減（dB）を「+3」「-2」「0」の形にする。</summary>
    public static FuncValueConverter<float, string> GainText { get; } = new(gain => gain.ToString("+0;-0;0", CultureInfo.CurrentCulture));
}
