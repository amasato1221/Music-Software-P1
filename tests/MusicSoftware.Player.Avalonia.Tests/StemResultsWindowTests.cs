using Avalonia.Input;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>パート分離の窓の「分離済みの曲」の一覧（Issue #174）。</summary>
public sealed class StemResultsWindowTests
{
    private static readonly string Folder = Path.Combine(SeparationFixture.SaveFolder, "曲");

    /// <summary>保存先に分離済みの曲を1つ作る</summary>
    private static void AddResult(SeparationFixture f)
    {
        f.Deps.CreateDirectory(Folder);
        foreach (StemKind kind in StemKinds.All)
        {
            f.Files[Path.Combine(Folder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[200]);
        }

        new StemResultCatalog(f.Deps).Write(Folder, SeparationFixture.Song, StemLayout.Four, StemVocalMode.Auto, new DateTime(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void 一覧が無ければ案内を出す() => Ui.Run(() =>
    {
        using StemSeparationViewModel vm = new SeparationFixture().CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        window.Show();
        TestWindow.Flush();

        Assert.True(window.NoResultsHint.IsVisible);
        Assert.False(window.ResultList.IsVisible);
        Assert.False(window.OpenSelectedResultButton.IsEffectivelyEnabled);
        window.Close();
    });

    [Fact]
    public void 窓を開くと探し直し_選んで開ける_ダブルクリックでも開ける() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        using StemSeparationViewModel real = f.CreateViewModel(windowOpen: false);
        Assert.Empty(real.Results);
        AddResult(f);   // 作ったあとに増えた結果も、窓を開けば一覧に出る
        var window = new StemSeparationWindow(real, () => null);
        window.Show();
        TestWindow.Flush();

        Assert.False(window.NoResultsHint.IsVisible);
        Assert.True(window.ResultList.IsVisible);
        Assert.Equal(1, window.ResultList.ItemCount);
        Assert.False(window.OpenSelectedResultButton.IsEffectivelyEnabled);

        window.OpenSelectedResult();   // 選んでいなければ何もしない
        Assert.False(real.HasStems);

        window.ResultList.SelectedIndex = 0;
        TestWindow.Flush();
        Assert.True(window.OpenSelectedResultButton.IsEffectivelyEnabled);
        window.ResultList.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        TestWindow.Flush();
        Assert.True(real.HasStems);
        Assert.Equal(Folder, real.ResultFolder);
        window.Close();
    });

    [Fact]
    public void XAMLの読み込み用の窓では開かない() => Ui.Run(() =>
    {
        new StemSeparationWindow().OpenSelectedResult();
    });
}
