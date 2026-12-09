using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>更新の系統（安定版／開発者版）のテスト。</summary>
public class UpdateChannelTests
{
    private static readonly DeviceChoice[] Outputs = { new("dev1", "スピーカー") };
    private static readonly string[] Midis = Array.Empty<string>();

    /// <summary>判定「系統が開発者版か」の真・偽と、定義にない値（偽の側）。</summary>
    [Theory]
    [InlineData(UpdateChannel.Stable, "win", false)]
    [InlineData(UpdateChannel.Developer, "dev", true)]
    [InlineData((UpdateChannel)99, "win", false)]
    public void 系統から探し先を決める(UpdateChannel channel, string expectedChannel, bool expectedPrerelease)
    {
        UpdateFeed feed = UpdateChannelPolicy.GetFeed(channel);
        Assert.Equal(expectedChannel, feed.VelopackChannel);
        Assert.Equal(expectedPrerelease, feed.IncludePrerelease);
    }

    [Fact]
    public void 探し先は値で比べる_同じ系統なら等しい()
    {
        Assert.Equal(UpdateChannelPolicy.GetFeed(UpdateChannel.Stable), UpdateChannelPolicy.GetFeed(UpdateChannel.Stable));
        Assert.NotEqual(UpdateChannelPolicy.GetFeed(UpdateChannel.Stable), UpdateChannelPolicy.GetFeed(UpdateChannel.Developer));
    }

    /// <summary>
    /// IsPreviewVersion の判定条件・条件網羅。
    /// 判定1「null か空白」、判定2「+ があるか」、判定3「+ より前に - があるか」。
    /// </summary>
    [Theory]
    [InlineData(null, false)]                    // 判定1 真（null）
    [InlineData("", false)]                      // 判定1 真（空）
    [InlineData("  ", false)]                    // 判定1 真（空白）
    [InlineData("0.11.0", false)]                // 判定2 偽・判定3 偽
    [InlineData("0.11.0-beta.1", true)]          // 判定2 偽・判定3 真
    [InlineData("0.11.0+abc", false)]            // 判定2 真・判定3 偽
    [InlineData("0.11.0+abc-def", false)]        // 判定2 真・- は + の後ろだけ（ビルド情報は無視）
    [InlineData("0.11.0-beta.2+abc", true)]      // 判定2 真・判定3 真
    public void 開発者版の版数か(string? version, bool expected)
    {
        Assert.Equal(expected, UpdateChannelPolicy.IsPreviewVersion(version));
    }

    [Fact]
    public void 選択肢_安定版が先頭で既定_表示名()
    {
        Assert.Equal(2, UpdateChannelChoice.All.Count);
        Assert.Equal(UpdateChannel.Stable, UpdateChannelChoice.All[0].Value);
        Assert.Equal(UpdateChannel.Developer, UpdateChannelChoice.All[1].Value);
        Assert.Equal("安定版（おすすめ）", UpdateChannelChoice.All[0].ToString());
    }

    /// <summary>Find の「見つかった／見つからない」の両方。</summary>
    [Theory]
    [InlineData(UpdateChannel.Stable, UpdateChannel.Stable)]
    [InlineData(UpdateChannel.Developer, UpdateChannel.Developer)]
    [InlineData((UpdateChannel)99, UpdateChannel.Stable)]
    public void 選択肢を探す_ない値は安定版(UpdateChannel value, UpdateChannel expected)
    {
        Assert.Equal(expected, UpdateChannelChoice.Find(value).Value);
    }

    [Fact]
    public void 設定の既定は安定版()
    {
        Assert.Equal(UpdateChannel.Stable, new AppSettings().UpdateChannel);
    }

    [Fact]
    public void 設定画面_保存された系統を選ぶ_設定へ反映する()
    {
        var vm = new SettingsViewModel(new AppSettings { UpdateChannel = UpdateChannel.Developer }, Outputs, Midis);
        Assert.Equal(UpdateChannel.Developer, vm.UpdateChannel.Value);
        Assert.Same(UpdateChannelChoice.All, vm.UpdateChannels);
        Assert.False(vm.UpdateChannelChanged);

        vm.UpdateChannel = vm.UpdateChannels[0];
        Assert.Equal(UpdateChannel.Stable, vm.ToSettings().UpdateChannel);
    }

    /// <summary>判定「選んだ系統 != 保存されていた系統」の真・偽（元の値2通り×選んだ値2通り）。</summary>
    [Theory]
    [InlineData(UpdateChannel.Stable, UpdateChannel.Stable, false)]
    [InlineData(UpdateChannel.Stable, UpdateChannel.Developer, true)]
    [InlineData(UpdateChannel.Developer, UpdateChannel.Stable, true)]
    [InlineData(UpdateChannel.Developer, UpdateChannel.Developer, false)]
    public void 設定画面_系統の変更判定(UpdateChannel original, UpdateChannel selected, bool expected)
    {
        var vm = new SettingsViewModel(new AppSettings { UpdateChannel = original }, Outputs, Midis);
        vm.UpdateChannel = UpdateChannelChoice.Find(selected);
        Assert.Equal(expected, vm.UpdateChannelChanged);
    }

    [Fact]
    public void 設定画面_nullを選ぶと安定版に戻す()
    {
        var vm = new SettingsViewModel(new AppSettings { UpdateChannel = UpdateChannel.Developer }, Outputs, Midis);
        vm.UpdateChannel = null!;
        Assert.Equal(UpdateChannel.Stable, vm.UpdateChannel.Value);
        Assert.True(vm.UpdateChannelChanged);
    }
}
