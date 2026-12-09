using System.Runtime.InteropServices;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Browser.Preview;
using NAudio.Wave;

namespace MusicSoftware.Browser.Tests;

/// <summary>OS ごとの読み込みを使う長さの取得・試聴用の読み込みのテスト。</summary>
public class PlatformAudioFilesTests
{
    [Fact]
    public void 長さを返し_試聴用に開ける()
    {
        using var files = new TestAudioFiles();
        string path = files.WriteWave("a.wav", 4800);
        var audio = new PlatformAudioFiles(BasicAudioFileReaders.Instance);

        Assert.Equal(TimeSpan.FromMilliseconds(100), audio.GetDuration(path));
        OpenedAudio opened = audio.Open(path);
        Assert.Equal(2, opened.Provider.WaveFormat.Channels);
        opened.Owner.Dispose();
    }

    /// <summary>例外の種類ごとの条件網羅（読めないファイルとして扱う種類はすべて null、それ以外は外へ出す）</summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(FormatException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(COMException))]
    public void 読めないファイルの長さは_不明(Type exceptionType)
    {
        var audio = new PlatformAudioFiles(new ThrowingReaders((Exception)Activator.CreateInstance(exceptionType)!));
        Assert.Null(audio.GetDuration("a.mp3"));
    }

    [Fact]
    public void 想定外の例外は_外へ出す()
    {
        var audio = new PlatformAudioFiles(new ThrowingReaders(new DivideByZeroException()));
        Assert.Throws<DivideByZeroException>(() => audio.GetDuration("a.mp3"));
    }

    [Fact]
    public void 読み込みがなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new PlatformAudioFiles(null!));
    }

    private sealed class ThrowingReaders(Exception exception) : IAudioFileReaders
    {
        public string DialogFilter => string.Empty;

        public WaveStream OpenForEditing(string path) => throw exception;

        public WaveStream OpenForPlayback(string path) => throw exception;
    }
}
