using MusicSoftware.Audio.Platform;

namespace MusicSoftware.Audio.Tests;

/// <summary>OS のメディア操作の窓口（Issue #172）の共通部分のテスト。</summary>
public class MediaSessionTests
{
    private static readonly NowPlayingInfo Song = new("曲", "歌手", "アルバム", null, true, true);

    [Fact]
    public void 曲なしの値()
    {
        Assert.Equal(string.Empty, NowPlayingInfo.Empty.Title);
        Assert.False(NowPlayingInfo.Empty.HasTrack);
        Assert.False(NowPlayingInfo.Empty.IsPlaying);
        Assert.Null(NowPlayingInfo.Empty.Cover);
    }

    [Fact]
    public void 使えない窓口は何もしない()
    {
        IMediaSession session = UnsupportedMediaSession.Instance;
        EventHandler<MediaCommand> handler = (_, _) => throw new InvalidOperationException();
        session.CommandReceived += handler;
        session.CommandReceived -= handler;
        session.Update(Song);
        Assert.Same(UnsupportedMediaSession.Instance, session);
    }

    [Fact]
    public void まとめる_どの窓口の操作も届き_曲はすべてへ渡す()
    {
        var a = new FakeSession();
        var b = new FakeSession();
        var composite = new CompositeMediaSession(new[] { a, b });
        var received = new List<(object? Sender, MediaCommand Command)>();
        composite.Update(Song);    // 受け取り手がいなくても落ちない
        a.Raise(MediaCommand.Next);
        composite.CommandReceived += (s, c) => received.Add((s, c));
        a.Raise(MediaCommand.Play);
        b.Raise(MediaCommand.Previous);
        Assert.Equal(new[] { MediaCommand.Play, MediaCommand.Previous }, received.Select(r => r.Command));
        Assert.All(received, r => Assert.Same(composite, r.Sender));

        composite.Update(NowPlayingInfo.Empty);
        Assert.Equal(new[] { Song, NowPlayingInfo.Empty }, a.Updates);
        Assert.Equal(new[] { Song, NowPlayingInfo.Empty }, b.Updates);
    }

    [Fact]
    public void まとめる_失敗した窓口があっても残りへ渡し_失敗を知らせる()
    {
        var failing = new FakeSession { Throw = true };
        var ok = new FakeSession();
        var errors = new List<Exception>();
        new CompositeMediaSession(new[] { failing, ok }, errors.Add).Update(Song);
        Assert.Single(errors);
        Assert.Single(ok.Updates);

        new CompositeMediaSession(new[] { failing, ok }).Update(Song);   // 知らせ先がなくても落ちない
        Assert.Equal(2, ok.Updates.Count);
    }

    [Fact]
    public void まとめる_引数のチェック()
    {
        Assert.Throws<ArgumentNullException>(() => new CompositeMediaSession(null!));
        Assert.Throws<ArgumentNullException>(() => new CompositeMediaSession(Array.Empty<IMediaSession>()).Update(null!));
    }

    /// <summary>タスクバーのボタン。条件 A=曲がある、B=再生中 の複数条件網羅（一時停止を見せるのは両方真のときだけ）。</summary>
    [Theory]
    [InlineData(false, false, false, false, "再生")]
    [InlineData(false, true, false, false, "再生")]
    [InlineData(true, false, false, true, "再生")]
    [InlineData(true, true, true, true, "一時停止")]
    public void タスクバーのボタンの見せ方(bool hasTrack, bool playing, bool showPause, bool canSkip, string description)
    {
        MediaButtonsState state = MediaButtonsState.From(new NowPlayingInfo("t", "a", "b", null, playing, hasTrack));
        Assert.Equal(showPause, state.ShowPause);
        Assert.Equal(canSkip, state.CanSkip);
        Assert.Equal(description, state.PlayPauseDescription);
        Assert.Throws<ArgumentNullException>(() => MediaButtonsState.From(null!));
    }

    private sealed class FakeSession : IMediaSession
    {
        public event EventHandler<MediaCommand>? CommandReceived;

        public List<NowPlayingInfo> Updates { get; } = new();

        public bool Throw { get; init; }

        public void Raise(MediaCommand command) => CommandReceived?.Invoke(this, command);

        public void Update(NowPlayingInfo info)
        {
            if (Throw)
            {
                throw new InvalidOperationException("失敗");
            }

            Updates.Add(info);
        }
    }
}
