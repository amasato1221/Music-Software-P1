using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Windows.Media;
using Windows.Media;

namespace MusicSoftware.Platform.Windows.Tests;

/// <summary>Windows のメディア操作（SystemMediaTransportControls、Issue #172）のテスト。Windows の CI でだけ動く。</summary>
public class SmtcMediaSessionTests
{
    /// <summary>押されたボタンとアプリの命令の対応（判定条件網羅：すべての分岐）。</summary>
    [Theory]
    [InlineData(SystemMediaTransportControlsButton.Play, MediaCommand.Play)]
    [InlineData(SystemMediaTransportControlsButton.Pause, MediaCommand.Pause)]
    [InlineData(SystemMediaTransportControlsButton.Next, MediaCommand.Next)]
    [InlineData(SystemMediaTransportControlsButton.Previous, MediaCommand.Previous)]
    [InlineData(SystemMediaTransportControlsButton.Stop, MediaCommand.Stop)]
    public void ボタンを命令にする(SystemMediaTransportControlsButton button, MediaCommand expected) =>
        Assert.Equal(expected, SmtcMediaSession.ToCommand(button));

    [Theory]
    [InlineData(SystemMediaTransportControlsButton.Record)]
    [InlineData(SystemMediaTransportControlsButton.FastForward)]
    [InlineData(SystemMediaTransportControlsButton.Rewind)]
    [InlineData(SystemMediaTransportControlsButton.ChannelUp)]
    [InlineData(SystemMediaTransportControlsButton.ChannelDown)]
    public void 使わないボタンは命令にしない(SystemMediaTransportControlsButton button) =>
        Assert.Null(SmtcMediaSession.ToCommand(button));

    [Fact]
    public void 作って曲を知らせて閉じられる()
    {
        Assert.Throws<ArgumentNullException>(() => SmtcMediaSession.TryCreate(null!));
        SmtcMediaSession? session = SmtcMediaSession.TryCreate(NullLogger.Instance);
        if (session is null)
        {
            return; // CI の Windows でメディア操作を使えない場合（ログに残して null を返すことは確かめた）
        }

        Assert.Throws<ArgumentNullException>(() => session.Update(null!));
        byte[] cover = [0x89, 0x50, 0x4E, 0x47];
        session.Update(new NowPlayingInfo("曲", "歌手", "アルバム", cover, true, true));
        session.Update(new NowPlayingInfo("曲", "歌手", "アルバム", cover, false, true));   // 同じ画像は作り直さない
        session.Update(new NowPlayingInfo("曲2", string.Empty, string.Empty, null, true, true));
        session.Update(NowPlayingInfo.Empty);
        session.Dispose();
        session.Dispose();                     // 2回目は何もしない
        session.Update(NowPlayingInfo.Empty);  // 閉じた後は何もしない
    }
}
