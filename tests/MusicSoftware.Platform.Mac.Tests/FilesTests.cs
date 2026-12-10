using MusicSoftware.Platform.Mac.Files;
using MusicSoftware.Platform.Mac.Shell;
using NAudio.Wave;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>afconvert を使う読み込み・変換、Finder・ごみ箱のテスト（コマンドは偽物）。</summary>
public class FilesTests
{
    [Theory]
    [InlineData(Afconvert.WavSampleFormat.Float32, "LEF32")]
    [InlineData(Afconvert.WavSampleFormat.Int16, "LEI16")]
    public void afconvertの引数(Afconvert.WavSampleFormat format, string dataFormat)
    {
        Assert.Equal(new[] { "-f", "WAVE", "-d", dataFormat, "in file.m4a", "out.wav" }, Afconvert.BuildArguments("in file.m4a", "out.wav", format));
    }

    [Fact]
    public void 元のファイルがなければ_変換せずに例外()
    {
        var runner = new FakeRunner();
        var afconvert = new Afconvert(runner);
        Assert.Throws<FileNotFoundException>(() => afconvert.ConvertToWav("ない.m4a", "out.wav", Afconvert.WavSampleFormat.Int16));
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void 変換できたら_afconvertを1回呼ぶ()
    {
        using var files = new TestAudioFiles();
        string source = files.WriteBroken("a.m4a");
        string dest = files.PathOf("a.wav");
        var runner = new FakeRunner { OnRun = args => File.WriteAllText(args[^1], "x") };

        new Afconvert(runner).ConvertToWav(source, dest, Afconvert.WavSampleFormat.Int16);

        Assert.Equal(Afconvert.CommandPath, Assert.Single(runner.Calls).File);
        Assert.True(File.Exists(dest));
    }

    [Fact]
    public void 変換に失敗したら_途中のファイルを消して例外()
    {
        using var files = new TestAudioFiles();
        string source = files.WriteBroken("a.xyz");
        string dest = files.PathOf("a.wav");
        var runner = new FakeRunner { ExitCode = 1, Error = "unsupported", OnRun = args => File.WriteAllText(args[^1], "x") };

        var ex = Assert.Throws<InvalidDataException>(() => new Afconvert(runner).ConvertToWav(source, dest, Afconvert.WavSampleFormat.Float32));

        Assert.Contains("unsupported", ex.Message);
        Assert.False(File.Exists(dest));
    }

    [Fact]
    public void WAVとAIFFは_変換せずに開く()
    {
        using var files = new TestAudioFiles();
        var runner = new FakeRunner();
        var readers = new MacAudioFileReaders(new Afconvert(runner), files.PathOf("tmp"));

        using (WaveStream wav = readers.OpenForEditing(files.WriteWave("a.wav", 480)))
        {
            Assert.IsType<WaveFileReader>(wav);
        }

        using (WaveStream aiff = readers.OpenForPlayback(files.WriteAiff("b.aif", 480)))
        {
            Assert.IsType<AiffFileReader>(aiff);
        }

        Assert.Empty(runner.Calls);
        Assert.Contains("*.m4a", readers.DialogFilter);
        Assert.DoesNotContain("*.wma", readers.DialogFilter);
    }

    [Fact]
    public void それ以外は_一時的なWAVに変えて読み_閉じたら消す()
    {
        using var files = new TestAudioFiles();
        string source = files.WriteBroken("a.mp3");
        string wav = files.WriteWave("src.wav", 4800);
        var runner = new FakeRunner { OnRun = args => File.Copy(wav, args[^1]) };
        string temp = files.PathOf("tmp");
        var readers = new MacAudioFileReaders(new Afconvert(runner), temp);

        WaveStream stream = readers.OpenForPlayback(source);
        string created = Assert.Single(Directory.GetFiles(temp));
        Assert.Equal(TimeSpan.FromMilliseconds(100), stream.TotalTime);
        Assert.Equal(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), stream.WaveFormat);
        stream.Position = 8;
        Assert.Equal(8, stream.Position);
        Assert.Equal(4800 * 8, stream.Length);
        var bytes = new byte[16];
        Assert.Equal(16, stream.Read(bytes, 0, 16));
        Assert.Equal(16, stream.Read(bytes.AsSpan()));
        stream.Dispose();

        Assert.False(File.Exists(created));
        Assert.Contains("LEF32", runner.Calls[0].Arguments);
    }

    [Fact]
    public void 変換したファイルがWAVとして読めなければ_一時ファイルを消して例外()
    {
        using var files = new TestAudioFiles();
        string source = files.WriteBroken("a.mp3");
        var runner = new FakeRunner { OnRun = args => File.WriteAllText(args[^1], "壊れたWAV") };
        string temp = files.PathOf("tmp");
        var readers = new MacAudioFileReaders(new Afconvert(runner), temp);

        Assert.ThrowsAny<Exception>(() => readers.OpenForEditing(source));
        Assert.Empty(Directory.GetFiles(temp));
    }

    [Fact]
    public void スマホの取り込みは_16bitのWAVに変える()
    {
        using var files = new TestAudioFiles();
        string source = files.WriteBroken("a.m4a");
        var runner = new FakeRunner { OnRun = args => File.WriteAllText(args[^1], "x") };

        new AfconvertWavConverter(new Afconvert(runner)).ConvertToWav(source, files.PathOf("a.wav"));

        Assert.Contains("LEI16", runner.Calls[0].Arguments);
    }

    [Fact]
    public void 部品がなければ_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new Afconvert(null!));
        Assert.Throws<ArgumentNullException>(() => new MacAudioFileReaders(null!, "tmp"));
        Assert.Throws<ArgumentNullException>(() => new MacAudioFileReaders(new Afconvert(new FakeRunner()), null!));
        Assert.Throws<ArgumentNullException>(() => new AfconvertWavConverter(null!));
        Assert.Throws<ArgumentNullException>(() => new MacDesktopShell(null!));
    }

    [Theory]
    [InlineData(true, new[] { "-R", "/a b/c.wav" })]
    [InlineData(false, new[] { "/a b/c.wav" })]
    public void openの引数は_ファイルなら選んだ状態_フォルダならそのまま(bool isFile, string[] expected)
    {
        Assert.Equal(expected, MacDesktopShell.BuildOpenArguments("/a b/c.wav", isFile));
    }

    [Fact]
    public void 見せるときは_ファイルかフォルダかでopenの引数を変える()
    {
        using var files = new TestAudioFiles();
        string file = files.WriteBroken("a.wav");
        var runner = new FakeRunner();
        var shell = new MacDesktopShell(runner);

        shell.Reveal(file);
        shell.Reveal(files.Folder);

        Assert.Equal(new[] { "-R", file }, runner.Calls[0].Arguments);
        Assert.Equal(new[] { files.Folder }, runner.Calls[1].Arguments);
        Assert.All(runner.Calls, c => Assert.Equal(MacDesktopShell.OpenCommandPath, c.File));
    }

    [Fact]
    public void ごみ箱へ移すファイルがなければ_例外()
    {
        var shell = new MacDesktopShell(new FakeRunner());
        Assert.Throws<FileNotFoundException>(() => shell.MoveToTrash(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav")));
    }

    [Fact]
    public void 本物のコマンドの実行は_終了コードとエラー出力を返す()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        CommandResult ok = ProcessCommandRunner.Instance.Run("/bin/sh", new[] { "-c", "echo out; echo err 1>&2; exit 3" });
        Assert.Equal(3, ok.ExitCode);
        Assert.Equal("err", ok.Error.Trim());
    }

    internal sealed class FakeRunner : ICommandRunner
    {
        public List<(string File, string[] Arguments)> Calls { get; } = new();

        public int ExitCode { get; init; }

        public string Error { get; init; } = string.Empty;

        public Action<string[]>? OnRun { get; init; }

        public CommandResult Run(string fileName, IReadOnlyList<string> arguments)
        {
            string[] args = arguments.ToArray();
            Calls.Add((fileName, args));
            OnRun?.Invoke(args);
            return new CommandResult(ExitCode, Error);
        }
    }
}
