using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Recovery;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーの自動保存と復元の窓口（IAutoSaveSource、Issue #104）。
/// 判定条件: 書き出し時の「再生中か」、復元時の「元のファイルがあるか」をそれぞれ真偽の両方で確かめる。
/// </summary>
public sealed class SequencerAutoSaveTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerModule? _module;

    private SequencerModule Module => _module ??= new SequencerModule(_env.CreateContext());

    private IAutoSaveSource Source => Module;

    public void Dispose() => _module?.Dispose();

    [Fact]
    public void 識別と名前はモードと同じ()
    {
        Assert.Equal(ModeIds.Sequencer, Source.AutoSaveId);
        Assert.Equal(SequencerMode.DisplayName, Source.AutoSaveName);
    }

    [Fact]
    public void 保存していない変更_変更すると真_保存すると偽()
    {
        Assert.False(Source.HasUnsavedChanges);
        Module.Sequencer.Tempo = 100;
        Assert.True(Source.HasUnsavedChanges);
        Module.Sequencer.Document.MarkSaved(Path.Combine(Path.GetTempPath(), "x.msproj"));
        Assert.False(Source.HasUnsavedChanges);
    }

    [Fact]
    public void 録音中は書き出さない()
    {
        Assert.False(Source.IsAutoSaveBusy);
        Module.Sequencer.ToggleRecord();
        Assert.True(Source.IsAutoSaveBusy);
        Module.Sequencer.ToggleRecord();
        Assert.False(Source.IsAutoSaveBusy);
    }

    [Fact]
    public void 書き出し_停止中_保存形式と同じ中身()
    {
        Module.Sequencer.Tempo = 100;
        AutoSaveSnapshot snapshot = Source.CaptureAutoSave();
        Assert.Equal(ProjectSerializer.Extension, snapshot.Extension);
        Assert.Null(snapshot.OriginalPath);
        Assert.Equal(100, ProjectSerializer.Deserialize(snapshot.Content).Tempo);
    }

    [Fact]
    public void 書き出し_再生中_プラグインに触らずに書き出す()
    {
        Module.Sequencer.Document.Load(SequencerProject.CreateDefault(), "C:/曲/元.msproj");
        Module.Sequencer.TogglePlay();
        Assert.True(Module.Sequencer.Player.IsPlaying);
        AutoSaveSnapshot snapshot = Source.CaptureAutoSave();
        Assert.Equal("C:/曲/元.msproj", snapshot.OriginalPath);
        Assert.NotEmpty(ProjectSerializer.Deserialize(snapshot.Content).Tracks);
        Module.Sequencer.TogglePlay();
    }

    [Fact]
    public void 復元_元のファイルあり_その名前で未保存として開く()
    {
        SequencerProject project = SequencerProject.CreateDefault();
        project.Tempo = 90;
        string path = Path.Combine(Path.GetTempPath(), "元の曲.msproj");

        Assert.True(Source.RestoreAutoSave(ProjectSerializer.Serialize(project), path));

        Assert.Equal(90, Module.Sequencer.Tempo);
        Assert.Equal(path, Module.Sequencer.Document.FilePath);
        Assert.True(Module.Sequencer.Document.IsDirty);
        Assert.Equal("元の曲 *", Module.Sequencer.Title);
        Assert.Equal("前回の作業を復元しました：元の曲.msproj（まだ保存していません）", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 復元_無題_無題のまま未保存として開く()
    {
        Assert.True(Source.RestoreAutoSave(ProjectSerializer.Serialize(SequencerProject.CreateDefault()), null));
        Assert.Null(Module.Sequencer.Document.FilePath);
        Assert.True(Module.Sequencer.Document.IsDirty);
        Assert.Equal("前回の作業を復元しました：無題（まだ保存していません）", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 復元_中身が壊れている_例外で今の曲は変えない()
    {
        Module.Sequencer.Tempo = 100;
        Assert.ThrowsAny<Exception>(() => Source.RestoreAutoSave("{ 壊れた", null));
        Assert.Equal(100, Module.Sequencer.Tempo);
    }
}
