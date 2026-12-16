using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Slicing;

namespace MusicSoftware.Player.Tests.Separation.Slicing;

/// <summary>パート分離の画面から、音の切り出しの画面を開く。</summary>
public sealed class StemSeparationSlicerTests
{
    private static readonly string Folder = Path.Combine(SeparationFixture.SaveFolder, "曲名");

    private static SeparationFixture WithStems()
    {
        var f = new SeparationFixture();
        foreach (StemKind kind in new[] { StemKind.Drums, StemKind.Bass })
        {
            f.Files[Path.Combine(Folder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[200]);
        }

        f.Dialogs.FolderResult = Folder;
        return f;
    }

    [Fact]
    public void パートを読み込むまでは開けない()
    {
        SeparationFixture f = WithStems();
        using StemSeparationViewModel vm = f.CreateViewModel();

        Assert.False(vm.CanSliceSamples);
        Assert.Null(vm.CreateSampleSlicer());
    }

    [Fact]
    public void 読み込むと開け_結果のフォルダのサンプルに保存する()
    {
        SeparationFixture f = WithStems();
        using StemSeparationViewModel vm = f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.OpenResultCommand.Execute(null);

        Assert.Contains(nameof(vm.CanSliceSamples), changed);
        Assert.True(vm.CanSliceSamples);
        using SampleSlicerViewModel slicer = vm.CreateSampleSlicer()!;
        Assert.Equal("曲名", slicer.SongName);
        Assert.Equal([StemKind.Drums, StemKind.Bass], slicer.Stems.Select(s => s.Kind));
        Assert.Equal(Path.Combine(Folder, "drums.wav"), slicer.Stems[0].Path);
        Assert.Equal(Path.Combine(Folder, "サンプル"), slicer.OutputFolder);
    }

    [Fact]
    public async Task 処理中は開けない()
    {
        SeparationFixture f = WithStems();
        using StemSeparationViewModel vm = f.CreateViewModel();
        vm.OpenResultCommand.Execute(null);
        (bool Busy, bool CanSlice)? during = null;
        f.Dialogs.SaveResult = Path.Combine(Folder, "mix.wav");
        f.OpenWriteThrows = _ =>
        {
            // 書き出し中（処理中）に確かめる
            during = (vm.IsBusy, vm.CanSliceSamples);
            return false;
        };

        await vm.ExportMixAsync();

        Assert.Equal((true, false), during);
        Assert.True(vm.CanSliceSamples);
    }
}
