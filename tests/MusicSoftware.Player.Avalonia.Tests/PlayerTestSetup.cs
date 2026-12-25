using MusicSoftware.Player.Download;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Avalonia.Tests;

/// <summary>プレイヤーの ViewModel を、取り込み・パート分離の有無を選んで作る。</summary>
internal sealed class PlayerTestSetup
{
    public PlayerTestSetup(bool withYouTube, bool withStems)
    {
        YouTube = withYouTube ? new YouTubeFixture() : null;
        Player = YouTube?.Player ?? new PlayerFixture();
        Stems = withStems ? new SeparationFixture() : null;
    }

    public PlayerFixture Player { get; }

    public YouTubeFixture? YouTube { get; }

    public SeparationFixture? Stems { get; }

    /// <summary>部品一式（偽物の再生エンジンなど＋選んだ取り込み・パート分離）</summary>
    public PlayerDependencies Deps
    {
        get
        {
            PlayerDependencies d = Player.Deps;
            return new PlayerDependencies
            {
                Engine = d.Engine,
                TagReader = d.TagReader,
                WaveformLoader = d.WaveformLoader,
                ChordAnalyzer = d.ChordAnalyzer,
                FileStore = d.FileStore,
                Time = d.Time,
                Random = d.Random,
                FileExists = d.FileExists,
                EnumerateFolder = d.EnumerateFolder,
                RunInBackground = d.RunInBackground,
                YouTube = YouTube?.Deps,
                StemSeparation = Stems?.Deps,
                StemTrackConversion = Stems?.TrackConversion,
            };
        }
    }

    public PlayerViewModel CreateViewModel(int tracks = 0)
    {
        var vm = new PlayerViewModel(Player.Context, Deps);
        vm.AddFiles(Enumerable.Range(0, tracks).Select(TestPaths.Song), playNow: false);
        return vm;
    }
}
