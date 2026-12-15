namespace MusicSoftware.Core.ViewModels;

/// <summary>ステータスバーの MIDI 機器一覧の1項目。</summary>
/// <param name="Name">デバイス名（null は「すべての機器」）</param>
/// <param name="Text">表示する文字</param>
/// <param name="IsSelected">いまの設定の項目か（チェックを付ける）</param>
/// <param name="IsEnabled">選べるか（「見つかりません」の案内は選べない）</param>
public sealed record MidiDeviceMenuItem(string? Name, string Text, bool IsSelected, bool IsEnabled);

/// <summary>
/// ステータスバー・設定画面で MIDI 入力の機器を選ぶための一覧を作り、状態の表示文を決める（詳細設計書 2.27、Issue #175）。
/// 設定の MidiInputDevice が null なら「すべての機器」を、名前ならその機器だけを使う。
/// </summary>
public static class MidiDeviceMenu
{
    /// <summary>すべての機器を使う項目の表示名</summary>
    public const string AllDevicesName = "すべての機器（自動）";

    /// <summary>機器がないときの案内</summary>
    public const string NoDeviceText = "MIDI 機器が見つかりません（つなぐと自動で使えます）";

    /// <summary>つながっていない機器に付ける文字</summary>
    public const string NotConnectedSuffix = "（つながっていません）";

    /// <summary>ステータスバーの一覧を作る。</summary>
    /// <param name="devices">いまつながっている MIDI 入力デバイス名</param>
    /// <param name="selected">設定に保存されているデバイス名（null はすべて）</param>
    public static IReadOnlyList<MidiDeviceMenuItem> Build(IEnumerable<string> devices, string? selected)
    {
        ArgumentNullException.ThrowIfNull(devices);
        List<string> list = devices.Distinct(StringComparer.Ordinal).ToList();
        var items = new List<MidiDeviceMenuItem>(list.Count + 2)
        {
            new(null, AllDevicesName, selected is null, true),
        };
        items.AddRange(list.Select(d => new MidiDeviceMenuItem(d, d, d == selected, true)));

        // 選んでいた機器が抜かれている場合も、選んだままであることが分かるように残す
        if (selected is not null && !list.Contains(selected, StringComparer.Ordinal))
        {
            items.Add(new MidiDeviceMenuItem(selected, selected + NotConnectedSuffix, true, true));
        }

        if (list.Count == 0)
        {
            items.Add(new MidiDeviceMenuItem(null, NoDeviceText, false, false));
        }

        return items;
    }

    /// <summary>設定画面の選択肢を作る（先頭は「すべての機器」。保存した機器が抜かれていても選択肢に残す）。</summary>
    /// <param name="devices">いまつながっている MIDI 入力デバイス名</param>
    /// <param name="selected">設定に保存されているデバイス名（null はすべて）</param>
    public static IReadOnlyList<DeviceChoice> SettingsChoices(IEnumerable<string> devices, string? selected)
    {
        ArgumentNullException.ThrowIfNull(devices);
        List<string> list = devices.Distinct(StringComparer.Ordinal).ToList();
        var choices = new List<DeviceChoice>(list.Count + 2) { new(null, AllDevicesName) };
        choices.AddRange(list.Select(n => new DeviceChoice(n, n)));
        if (selected is not null && !list.Contains(selected, StringComparer.Ordinal))
        {
            choices.Add(new DeviceChoice(selected, selected + NotConnectedSuffix));
        }

        return choices;
    }

    /// <summary>ステータスバーの表示（「MIDI: 未接続」「MIDI: 機器名」「MIDI: 機器名 ほか1台」）。</summary>
    /// <param name="openDevices">開いているデバイス名</param>
    public static string StatusText(IReadOnlyList<string> openDevices)
    {
        ArgumentNullException.ThrowIfNull(openDevices);
        return openDevices.Count switch
        {
            0 => "MIDI: 未接続",
            1 => $"MIDI: {openDevices[0]}",
            _ => $"MIDI: {openDevices[0]} ほか{openDevices.Count - 1}台",
        };
    }

    /// <summary>ボタンのヒント（開いている機器を全部並べる）。</summary>
    /// <param name="openDevices">開いているデバイス名</param>
    public static string ToolTip(IReadOnlyList<string> openDevices)
    {
        ArgumentNullException.ThrowIfNull(openDevices);
        return openDevices.Count == 0
            ? "MIDI キーボードがつながっていません。つなぐと自動で使えます。クリックして機器を選ぶ"
            : $"使っている MIDI 機器: {string.Join("、", openDevices)}。クリックして機器を選ぶ";
    }

    /// <summary>つないだ・外れたときにステータスバーへ出す文（どちらもなければ null）。</summary>
    /// <param name="added">新しく開いた機器</param>
    /// <param name="removed">外れた機器</param>
    public static string? ChangeMessage(IReadOnlyList<string> added, IReadOnlyList<string> removed)
    {
        ArgumentNullException.ThrowIfNull(added);
        ArgumentNullException.ThrowIfNull(removed);
        string? connected = added.Count > 0 ? $"MIDI キーボードをつなぎました: {string.Join("、", added)}" : null;
        string? disconnected = removed.Count > 0 ? $"MIDI キーボードが外れました: {string.Join("、", removed)}" : null;
        return (connected, disconnected) switch
        {
            (not null, not null) => $"{connected}／{disconnected}",
            (not null, null) => connected,
            (null, not null) => disconnected,
            _ => null,
        };
    }
}
