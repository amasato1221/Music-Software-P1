using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Tests.Fakes;

namespace MusicSoftware.Sampler.Tests;

/// <summary>
/// サンプラーのファイルメニュー対応（新規＝新しいキット、開く＝選んだキット、保存＝キット）のテスト（U-AF-xx）。
/// 条件の組み合わせは docs/tests/ファイルメニュー_テスト仕様書.md の MCC 表。
/// </summary>
public sealed class SamplerFileCommandTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeServices _s = new();

    public void Dispose() => _dir.Dispose();

    private SamplerModeModule Create() => (SamplerModeModule)SamplerMode.Create(_s.CreateContext(), new FakeDecoder(), _dir.Path);

    [Fact]
    public void U_AF_01_対応する操作は新規_開く_保存_最近使ったファイルには記録しない()
    {
        using SamplerModeModule m = Create();
        IFileCommandMode files = m;
        Assert.Equal("キット", files.FileCommandName(FileCommand.New));
        Assert.Equal("選んだキット", files.FileCommandName(FileCommand.Open));
        Assert.Equal("キット", files.FileCommandName(FileCommand.Save));
        Assert.Null(files.FileCommandName(FileCommand.SaveAs));
        Assert.Null(files.FileCommandName(FileCommand.Export));
        int used = 0;
        files.FileUsed += (_, _) => used++;
        files.FileUsed -= (_, _) => used++;
        Assert.False(files.OpenRecentFile(Path.Combine(_dir.Path, "kit.json")));
        Assert.Equal(0, used);
    }

    [Fact]
    public void U_AF_02_保存_新規_開くは画面のボタンと同じ()
    {
        using SamplerModeModule m = Create();
        Assert.True(m.CanExecuteFileCommand(FileCommand.New));
        Assert.False(m.CanExecuteFileCommand(FileCommand.Open));          // キットを選んでいない

        m.SamplerViewModel.KitName = "ドラム";
        m.ExecuteFileCommand(FileCommand.Save);
        Assert.Contains("ドラム", m.SamplerViewModel.KitNames);
        Assert.Equal("ドラム", m.SamplerViewModel.SelectedKitName);

        m.ExecuteFileCommand(FileCommand.New);
        Assert.Equal(string.Empty, m.SamplerViewModel.KitName);

        Assert.True(m.CanExecuteFileCommand(FileCommand.Open));           // 選んでいる
        m.ExecuteFileCommand(FileCommand.Open);
        Assert.Contains("キット「ドラム」を開きました", _s.Status.Messages);
    }

    [Fact]
    public void U_AF_03_録音中はどれも押せない()
    {
        using SamplerModeModule m = Create();
        m.SamplerViewModel.RecordCommand.Execute(null);
        Assert.True(m.SamplerViewModel.IsRecording);
        Assert.False(m.CanExecuteFileCommand(FileCommand.New));
        Assert.False(m.CanExecuteFileCommand(FileCommand.Save));
        m.SamplerViewModel.RecordCommand.Execute(null);
    }
}
