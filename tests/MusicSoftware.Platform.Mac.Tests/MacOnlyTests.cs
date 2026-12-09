using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using MusicSoftware.Platform.Mac.Audio;
using MusicSoftware.Platform.Mac.Files;
using MusicSoftware.Platform.Mac.Midi;
using MusicSoftware.Platform.Mac.Shell;
using NAudio.Wave;

namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>Mac の機能を実際に使うテスト（macOS の CI でだけ動かす）。</summary>
public class MacOnlyTests
{
    [MacFact]
    public void afconvertで_M4Aにしたものを読み戻せる()
    {
        using var files = new TestAudioFiles();
        string wav = files.WriteWave("a.wav", 48000, new WaveFormat(48000, 16, 2));
        string m4a = files.PathOf("a.m4a");
        CommandResult result = ProcessCommandRunner.Instance.Run(Afconvert.CommandPath, new[] { "-f", "m4af", "-d", "aac", wav, m4a });
        Assert.Equal(0, result.ExitCode);

        var readers = new MacAudioFileReaders(new Afconvert(ProcessCommandRunner.Instance), files.PathOf("tmp"));
        using WaveStream stream = readers.OpenForPlayback(m4a);
        Assert.InRange(stream.TotalTime.TotalSeconds, 0.9, 1.2);
        // afconvert は拡張形式（WAVE_FORMAT_EXTENSIBLE）の 32bit float で書く。NAudio はそのままサンプルとして読める
        Assert.Equal(32, stream.WaveFormat.BitsPerSample);
        var buffer = new float[960];
        Assert.Equal(960, stream.AsSamples().Read(buffer));

        string converted = files.PathOf("phone.wav");
        new AfconvertWavConverter(new Afconvert(ProcessCommandRunner.Instance)).ConvertToWav(m4a, converted);
        using var reader = new WaveFileReader(converted);
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
    }

    [MacFact]
    public void Macが読めないファイルは_例外()
    {
        using var files = new TestAudioFiles();
        var readers = new MacAudioFileReaders(new Afconvert(ProcessCommandRunner.Instance), files.PathOf("tmp"));
        Assert.Throws<InvalidDataException>(() => readers.OpenForEditing(files.WriteBroken("a.mp3")));
    }

    [MacFact]
    public void ごみ箱へ移せる()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ms-trash-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "ごみ箱のテスト");
        new MacDesktopShell(ProcessCommandRunner.Instance).MoveToTrash(path);
        Assert.False(File.Exists(path));
    }

    [MacFact]
    public void PortAudioのデバイス一覧を読める()
    {
        var output = new PortAudioOutput(NullLogger.Instance);
        var input = new PortAudioInput(NullLogger.Instance);
        IReadOnlyList<AudioDeviceInfo> outputs = output.GetDevices();
        IReadOnlyList<AudioDeviceInfo> inputs = input.GetDevices();
        Assert.True(outputs.Count(d => d.IsDefault) <= 1);
        Assert.True(inputs.Count(d => d.IsDefault) <= 1);
    }

    [MacFact]
    public void 出力は_デバイスがあれば開けて_なければ例外()
    {
        using var output = new PortAudioOutput(NullLogger.Instance);
        int changed = 0;
        output.DeviceChanged += (_, _) => changed++;
        if (output.GetDevices().Count == 0)
        {
            Assert.Throws<InvalidOperationException>(() => output.Start(null, 50));
            return;
        }

        output.Start("ないデバイス", 50);
        Assert.True(output.IsDeviceOpen);
        Assert.Equal(1, changed);
    }

    [MacFact]
    public void MIDIの一覧を読めて_デバイスがなければ開かない()
    {
        using var midi = new CoreMidiInput(NullLogger.Instance);
        IReadOnlyList<string> devices = midi.GetDevices();
        midi.Open("ないデバイス");
        Assert.Null(midi.CurrentDevice);
        if (devices.Count > 0)
        {
            midi.Open(null);
            Assert.Equal(devices[0], midi.CurrentDevice);
            midi.Close();
            Assert.Null(midi.CurrentDevice);
        }
    }
}
