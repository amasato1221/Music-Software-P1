using Avalonia.Automation;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>パート分離の窓の速度・キー・A-B リピート（Issue #174 の改善案3）。</summary>
public sealed class StemPracticeWindowTests
{
    [Fact]
    public void 速度とキーのつまみとA_Bボタンが使える() => Ui.Run(() =>
    {
        var f = new SeparationFixture();
        string folder = Path.Combine(SeparationFixture.SaveFolder, "曲");
        foreach (StemKind kind in StemKinds.All)
        {
            f.Files[Path.Combine(folder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[44100 * 2]);
        }

        f.Dialogs.FolderResult = folder;
        using StemSeparationViewModel vm = f.CreateViewModel();
        var window = new StemSeparationWindow(vm, () => null);
        window.Show();
        vm.OpenResultCommand.Execute(null);
        TestWindow.Flush();

        Assert.Equal("キー", AutomationProperties.GetName(window.StemPitchSlider));
        Assert.Equal("速度", AutomationProperties.GetName(window.StemSpeedSlider));
        window.StemPitchSlider.Value = 3;
        window.StemSpeedSlider.Value = 0.75;
        TestWindow.Flush();
        Assert.Equal(3, vm.PitchSemitones);
        Assert.Equal(0.75, vm.Speed);

        Assert.True(window.StemABButton.IsEffectivelyEnabled);
        vm.ABRepeatCommand.Execute(null);
        Assert.Equal(ABRepeatState.PointASet, vm.ABRepeatState);
        window.Close();
    });
}
