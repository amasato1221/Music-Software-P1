using MusicSoftware.Audio.Modes;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>プレイリストの曲の「分離済み」の印のテスト（Issue #174）。</summary>
public class PlayerSeparatedMarkTests
{
    private static readonly FileStamp Stamp = new(1234, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    private static (SeparationFixture S, PlayerViewModel Vm) Create(bool withStems, Action<SeparationFixture>? prepare = null)
    {
        var f = new PlayerFixture();
        var s = new SeparationFixture();
        prepare?.Invoke(s);
        ModeContext baseContext = f.Context;
        var context = new ModeContext
        {
            Dispatcher = baseContext.Dispatcher,
            Dialogs = baseContext.Dialogs,
            Settings = baseContext.Settings,
            Logger = baseContext.Logger,
            Status = baseContext.Status,
            Navigator = null!,
            AudioOutput = s.Output,
            AudioInput = null!,
            MidiInput = null!,
            SynthesizerFactory = null!,
            PlaylistSink = null!,
        };
        PlayerDependencies baseDeps = f.Deps;
        var deps = new PlayerDependencies
        {
            Engine = baseDeps.Engine,
            TagReader = baseDeps.TagReader,
            WaveformLoader = baseDeps.WaveformLoader,
            ChordAnalyzer = baseDeps.ChordAnalyzer,
            FileStore = baseDeps.FileStore,
            Time = baseDeps.Time,
            FileExists = baseDeps.FileExists,
            RunInBackground = baseDeps.RunInBackground,
            StemSeparation = withStems ? s.Deps : null,
        };
        return (s, new PlayerViewModel(context, deps));
    }

    /// <summary>曲 path を分離済みにする（保存先に結果と記録を作る）</summary>
    private static void Separated(SeparationFixture s, string path, string name)
    {
        s.Stamps[path] = Stamp;
        string folder = Path.Combine(SeparationFixture.SaveFolder, name);
        s.Deps.CreateDirectory(folder);
        s.Files[Path.Combine(folder, "drums.wav")] = [1];
        new StemResultCatalog(s.Deps).Write(folder, path, StemLayout.Four, StemVocalMode.Auto, DateTime.UtcNow);
    }

    [Fact]
    public void 曲を足すと分離済みの曲に印が付く()
    {
        var (_, vm) = Create(withStems: true, s => Separated(s, TestPaths.Song(0), "a"));
        using var _ = vm;

        vm.AddFiles([TestPaths.Song(0), TestPaths.Song(1)], playNow: false);

        Assert.True(vm.Tracks[0].IsSeparated);
        Assert.False(vm.Tracks[1].IsSeparated);
    }

    [Fact]
    public void 分離済みの一覧が変わると印を付け直す()
    {
        var (s, vm) = Create(withStems: true);
        using var _ = vm;
        vm.AddFiles([TestPaths.Song(1)], playNow: false);
        Assert.False(vm.Tracks[0].IsSeparated);
        var changed = new List<string?>();
        vm.Tracks[0].PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Separated(s, TestPaths.Song(1), "b");
        vm.StemSeparation!.RefreshResults();

        Assert.True(vm.Tracks[0].IsSeparated);
        Assert.Equal(new[] { nameof(Models.Track.IsSeparated) }, changed);

        vm.Tracks.Clear();   // 曲を消しても（足した曲が無い変更でも）落ちない
        vm.StemSeparation.RefreshResults();
    }

    [Fact]
    public void パート分離を使えなければ印は付かない()
    {
        var (_, vm) = Create(withStems: false, s => Separated(s, TestPaths.Song(0), "a"));
        using var _ = vm;

        vm.AddFiles([TestPaths.Song(0)], playNow: false);

        Assert.False(vm.Tracks[0].IsSeparated);
    }
}
