using System.Text.Json;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>
/// 同梱した本物の Basic Pitch モデルで、元の Python 版（basic-pitch 0.4.0）と同じ結果になるかを確かめる。
/// 答えは TestData/BasicPitch/make_reference.py で作ったもの（合成した音：C4・E4・G4 と、C3＋C5 の和音）。
/// </summary>
public sealed class BasicPitchReferenceTests
{
    private static string DataPath(string name) => Path.Combine(AppContext.BaseDirectory, "Separation", "TestData", "BasicPitch", name);

    /// <summary>同梱したモデルの場所</summary>
    internal static string ModelPath => Path.Combine(AppContext.BaseDirectory, "Models", "BasicPitch", BasicPitch.ModelFileName);

    private static float[] ReadFloats(string name)
    {
        byte[] bytes = File.ReadAllBytes(DataPath(name));
        var values = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }

    [Fact]
    public void モデルの出力が_Python版と同じになる()
    {
        float[] audio = ReadFloats("input_22050.f32");
        using OnnxBasicPitchModel model = OnnxBasicPitchModel.Open(ModelPath, OnnxComputeOptions.CpuOnly);
        var reports = new List<double>();
        NotePosteriors result = NotePosteriorRunner.Run(model, audio, new SyncProgress(reports.Add), CancellationToken.None);

        float[] expectedNote = ReadFloats("note.f32");
        float[] expectedOnset = ReadFloats("onset.f32");
        Assert.Equal(expectedNote.Length / BasicPitch.PitchCount, result.FrameCount);
        Assert.Equal(expectedNote.Length, result.Frames.Length);
        for (int i = 0; i < expectedNote.Length; i++)
        {
            Assert.True(Math.Abs(expectedNote[i] - result.Frames[i]) < 1e-3, $"note[{i}]");
            Assert.True(Math.Abs(expectedOnset[i] - result.Onsets[i]) < 1e-3, $"onset[{i}]");
        }

        Assert.Equal(NotePosteriorRunner.WindowCount(audio.Length), reports.Count);
        Assert.Equal(1.0, reports[^1]);
    }

    [Fact]
    public void 取り出した音符が_Python版と同じになる()
    {
        float[] note = ReadFloats("note.f32");
        float[] onset = ReadFloats("onset.f32");
        var posteriors = new NotePosteriors(note.Length / BasicPitch.PitchCount, BasicPitch.PitchCount, note, onset);
        IReadOnlyList<TranscribedNote> notes = NoteDecoder.Decode(posteriors, new NoteDecoderOptions());

        double[][] expected = JsonSerializer.Deserialize<double[][]>(File.ReadAllText(DataPath("notes.json")))!;
        Assert.Equal(expected.Length, notes.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i][0], notes[i].StartSeconds, 3);
            Assert.Equal(expected[i][1], notes[i].EndSeconds, 3);
            Assert.Equal((int)expected[i][2], notes[i].Note);
            Assert.Equal(expected[i][3], notes[i].Amplitude, 3);
        }

        // 合成した音の基音（C4・E4・G4・C3・C5）がすべて入っている
        Assert.Subset(notes.Select(n => n.Note).ToHashSet(), new HashSet<int> { 60, 64, 67, 48, 72 });
    }

    /// <summary>その場で呼ぶ IProgress（Progress&lt;T&gt; は別スレッドに回るため）</summary>
    internal sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
