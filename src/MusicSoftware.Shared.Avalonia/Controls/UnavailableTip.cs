using Avalonia.Data.Converters;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Shared.Avalonia.Controls;

/// <summary>
/// 「使えるか」（bool）を、使えないときだけ理由の文字列にするコンバーター（使えるときは null でツールチップを出さない）。
/// 例: ToolTip.Tip="{Binding IsVst3Available, Converter={x:Static c:UnavailableTip.Vst3}}" ToolTip.ShowOnDisabled="True"
/// </summary>
public static class UnavailableTip
{
    /// <summary>VST3 プラグインが使えない理由</summary>
    public static IValueConverter Vst3 { get; } = For(PlatformLimitNotice.Vst3);

    /// <summary>MP3 に変換できない理由</summary>
    public static IValueConverter Mp3Convert { get; } = For(PlatformLimitNotice.Mp3Convert);

    /// <summary>理由を決めてコンバーターを作る。bool 以外の値は「使えない」とみなす。</summary>
    /// <param name="reason">使えないときに出す理由</param>
    public static IValueConverter For(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new FuncValueConverter<object?, string?>(v => PlatformLimitNotice.ReasonIfUnavailable(v is true, reason));
    }
}
