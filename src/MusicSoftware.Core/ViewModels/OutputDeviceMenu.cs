namespace MusicSoftware.Core.ViewModels;

/// <summary>ステータスバーの出力デバイス一覧の1項目。</summary>
/// <param name="Id">デバイスID（null は既定のデバイス）</param>
/// <param name="Name">表示名</param>
/// <param name="IsSelected">いま使っている項目か（チェックを付ける）</param>
public sealed record OutputDeviceMenuItem(string? Id, string Name, bool IsSelected);

/// <summary>
/// ステータスバーから出力デバイスを選ぶための一覧を作る。
/// 先頭は必ず「既定のデバイス」。保存されたデバイスが見つからない（抜かれた等）場合は、
/// 実際には既定のデバイスで鳴っているため「既定のデバイス」に印を付ける。
/// </summary>
public static class OutputDeviceMenu
{
    /// <summary>既定のデバイスの表示名</summary>
    public const string DefaultName = "既定のデバイス";

    /// <summary>一覧を作る。</summary>
    /// <param name="devices">いま使える出力デバイス（既定のデバイスは含めない）</param>
    /// <param name="currentId">設定に保存されている出力デバイスID（null は既定）</param>
    public static IReadOnlyList<OutputDeviceMenuItem> Build(IEnumerable<DeviceChoice> devices, string? currentId)
    {
        ArgumentNullException.ThrowIfNull(devices);
        List<DeviceChoice> list = devices.Where(d => d.Id is not null).ToList();
        bool useDefault = currentId is null || !list.Exists(d => d.Id == currentId);

        var items = new List<OutputDeviceMenuItem>(list.Count + 1)
        {
            new(null, DefaultName, useDefault),
        };
        items.AddRange(list.Select(d => new OutputDeviceMenuItem(d.Id, d.Name, d.Id == currentId)));
        return items;
    }
}
