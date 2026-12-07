using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>WavExporter（WAV 書き出し）のテスト。</summary>
public class WavExporterTests
{
    private static SequencerProject OneNote()
    {
        SequencerProject p = SequencerProject.CreateDefault();
        p.Tracks[0].Volume = 1f;
        p.Tracks[0].InstrumentPreset = "ピアノ";
        p.Tracks[0].Notes.Add(new NoteEvent(0, 480, 60, 100));

        // ループは書き出しでは無視する
        p.Loop = new LoopRange { Enabled = true, StartTick = 0, EndTick = 120 };
        return p;
    }

    [Fact]
    public void 長さ_最後のノートの終わりに2秒を足す()
    {
        Assert.Equal(24000 + 96000, WavExporter.CalculateFrames(OneNote()));
        Assert.Equal(96000, WavExporter.CalculateFrames(SequencerProject.CreateDefault()));
        Assert.Throws<ArgumentNullException>(() => WavExporter.CalculateFrames(null!));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    public void 書き出し_48kHzステレオ_指定のビット数_楽器は破棄(int bits)
    {
        var factory = new FakeSynthFactory();
        var ms = new MemoryStream();
        var reports = new List<double>();
        long frames = WavExporter.Export(OneNote(), factory, ms, bits, new SyncProgress(reports.Add), CancellationToken.None);
        Assert.Equal(120000, frames);
        Assert.True(ms.CanWrite);

        ms.Position = 0;
        using var reader = new WaveFileReader(ms);
        Assert.Equal(48000, reader.WaveFormat.SampleRate);
        Assert.Equal(2, reader.WaveFormat.Channels);
        Assert.Equal(bits, reader.WaveFormat.BitsPerSample);
        Assert.Equal(120000, reader.SampleCount);
        Assert.Equal("ピアノ", factory.Presets[0]);
        Assert.True(factory.Created[0].Disposed);
        Assert.Equal(1.0, reports[^1]);
        Assert.Equal(reports.Distinct().Count(), reports.Count);

        // 最初のノートの間は音があり、終わった後は無音
        ISampleProvider samples = reader.ToSampleProvider();
        var buf = new float[2];
        samples.Read(buf);
        Assert.Equal(0.1f, buf[0], 3);
    }

    [Fact]
    public void 書き出し_進捗なしでもよい()
    {
        long frames = WavExporter.Export(SequencerProject.CreateDefault(), new FakeSynthFactory(), new MemoryStream(), 16, null, CancellationToken.None);
        Assert.Equal(96000, frames);
    }

    [Fact]
    public void 書き出し_中止すると例外_楽器は破棄()
    {
        var factory = new FakeSynthFactory();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => WavExporter.Export(OneNote(), factory, new MemoryStream(), 16, null, cts.Token));
        Assert.True(factory.Created[0].Disposed);
    }

    [Fact]
    public void 書き出し_引数の確認()
    {
        var f = new FakeSynthFactory();
        Assert.Throws<ArgumentNullException>(() => WavExporter.Export(null!, f, new MemoryStream(), 16, null, default));
        Assert.Throws<ArgumentNullException>(() => WavExporter.Export(OneNote(), null!, new MemoryStream(), 16, null, default));
        Assert.Throws<ArgumentNullException>(() => WavExporter.Export(OneNote(), f, null!, 16, null, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => WavExporter.Export(OneNote(), f, new MemoryStream(), 8, null, default));
    }

    [Fact]
    public void ファイルへ書き出し_成功すれば一時ファイルは残らない()
    {
        using var dir = new TempDir();
        string path = dir.File("out.wav");
        WavExporter.ExportToFile(OneNote(), new FakeSynthFactory(), path, 16, null, CancellationToken.None);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void ファイルへ書き出し_中止したら書きかけを消す()
    {
        using var dir = new TempDir();
        string path = dir.File("out.wav");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => WavExporter.ExportToFile(OneNote(), new FakeSynthFactory(), path, 16, null, cts.Token));
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void 変換_範囲外は丸める_リトルエンディアン()
    {
        var bytes = new byte[12];
        Assert.Equal(6, WavExporter.Encode(new[] { 2f, -2f, 0f }, bytes, 16));
        Assert.Equal(new byte[] { 0xFF, 0x7F, 0x01, 0x80, 0, 0 }, bytes[..6]);
        Assert.Equal(9, WavExporter.Encode(new[] { 1f, -1f, 0f }, bytes, 24));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0x7F, 0x01, 0x00, 0x80, 0, 0, 0 }, bytes[..9]);
    }

    /// <summary>同じスレッドで呼ぶ進捗（Progress&lt;T&gt; は別スレッドで呼ぶため使わない）。</summary>
    private sealed class SyncProgress(Action<double> action) : IProgress<double>
    {
        public void Report(double value) => action(value);
    }
}
