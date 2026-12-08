using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

public class OutputDeviceMenuTests
{
    private static readonly DeviceChoice[] Devices =
    {
        new("id-a", "スピーカー A"),
        new("id-b", "ヘッドホン B"),
    };

    [Fact]
    public void 一覧_引数null_例外()
    {
        Assert.Throws<ArgumentNullException>(() => OutputDeviceMenu.Build(null!, null));
    }

    [Fact]
    public void 一覧_既定を選択中_先頭の既定に印()
    {
        // 条件1: currentId is null = 真（短絡で条件2は評価しない）
        IReadOnlyList<OutputDeviceMenuItem> items = OutputDeviceMenu.Build(Devices, null);
        Assert.Equal(
            new[]
            {
                new OutputDeviceMenuItem(null, "既定のデバイス", true),
                new OutputDeviceMenuItem("id-a", "スピーカー A", false),
                new OutputDeviceMenuItem("id-b", "ヘッドホン B", false),
            },
            items);
    }

    [Fact]
    public void 一覧_保存したデバイスがある_そのデバイスに印()
    {
        // 条件1 = 偽、条件2（見つからない）= 偽 → 既定ではない
        IReadOnlyList<OutputDeviceMenuItem> items = OutputDeviceMenu.Build(Devices, "id-b");
        Assert.Equal(new[] { false, false, true }, items.Select(i => i.IsSelected));
        Assert.Equal(new string?[] { null, "id-a", "id-b" }, items.Select(i => i.Id));
    }

    [Fact]
    public void 一覧_保存したデバイスが見つからない_既定に印()
    {
        // 条件1 = 偽、条件2（見つからない）= 真 → 既定（実際に既定で鳴っているため）
        IReadOnlyList<OutputDeviceMenuItem> items = OutputDeviceMenu.Build(Devices, "id-抜かれた");
        Assert.Equal(new[] { true, false, false }, items.Select(i => i.IsSelected));
    }

    [Fact]
    public void 一覧_デバイスなし_既定だけ()
    {
        IReadOnlyList<OutputDeviceMenuItem> items = OutputDeviceMenu.Build(Array.Empty<DeviceChoice>(), "id-a");
        Assert.Equal(new[] { new OutputDeviceMenuItem(null, OutputDeviceMenu.DefaultName, true) }, items);
    }

    [Fact]
    public void 一覧_IDなしの項目は除く_既定が重複しない()
    {
        IReadOnlyList<OutputDeviceMenuItem> items = OutputDeviceMenu.Build(new[] { new DeviceChoice(null, "既定もどき"), Devices[0] }, null);
        Assert.Equal(new[] { "既定のデバイス", "スピーカー A" }, items.Select(i => i.Name));
    }
}
