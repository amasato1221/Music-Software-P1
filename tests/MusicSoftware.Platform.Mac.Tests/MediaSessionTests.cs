using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Shell;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>Mac のメディア操作（Issue #172）のテスト。対応表と状態の決め方はどの OS でも、OS の呼び出しは macOS でだけ確かめる。</summary>
public class MediaSessionTests
{
    [Fact]
    public void 対応表_すべての命令を1回ずつ_メソッド名は重ならない()
    {
        Assert.Equal(Enum.GetValues<MediaCommand>().OrderBy(c => c), MacMediaSession.Commands.Select(c => c.Command).OrderBy(c => c));
        Assert.Equal(MacMediaSession.Commands.Count, MacMediaSession.Commands.Select(c => c.Handler).Distinct().Count());
        Assert.All(MacMediaSession.Commands, c => Assert.EndsWith(":", c.Handler));
    }

    [Fact]
    public void メソッド名から命令_知らない名前はnull()
    {
        foreach ((_, string handler, MediaCommand command) in MacMediaSession.Commands)
        {
            Assert.Equal(command, MacMediaSession.CommandFor(handler));
        }

        Assert.Null(MacMediaSession.CommandFor("unknown:"));
    }

    /// <summary>「再生中」の状態。条件 A=曲がある、B=再生中（曲がなければ B は見ない）。</summary>
    [Theory]
    [InlineData(false, false, 3)]
    [InlineData(false, true, 3)]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 2)]
    public void 再生の状態(bool hasTrack, bool playing, int expected) =>
        Assert.Equal(expected, MacMediaSession.PlaybackState(new NowPlayingInfo("t", "a", "b", null, playing, hasTrack)));

    [Fact]
    public void 作る_引数のチェックとMac以外ではnull()
    {
        Assert.Throws<ArgumentNullException>(() => MacMediaSession.TryCreate(null!));
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Null(MacMediaSession.TryCreate(NullLogger.Instance));
        }
    }

    [MacFact]
    public void Macでは作って曲を知らせられる()
    {
        MacMediaSession? session = MacMediaSession.TryCreate(NullLogger.Instance);
        Assert.NotNull(session);
        Assert.Throws<ArgumentNullException>(() => session.Update(null!));
        session.Update(new NowPlayingInfo("曲", "歌手", "アルバム", null, true, true));
        session.Update(new NowPlayingInfo("曲", string.Empty, string.Empty, null, false, true));
        session.Update(NowPlayingInfo.Empty);
    }
}
