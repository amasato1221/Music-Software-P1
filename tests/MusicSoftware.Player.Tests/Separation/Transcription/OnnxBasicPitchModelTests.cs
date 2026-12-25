using Microsoft.ML.OnnxRuntime;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class OnnxBasicPitchModelTests
{
    [Fact]
    public void 同梱したモデルを開ける_入出力の長さを確かめる()
    {
        using OnnxBasicPitchModel model = OnnxBasicPitchModel.Open(BasicPitchReferenceTests.ModelPath, OnnxComputeOptions.CpuOnly);
        var frames = new float[BasicPitch.WindowFrames * BasicPitch.PitchCount];
        var onsets = new float[frames.Length];
        model.Run(new float[BasicPitch.WindowSamples], frames, onsets);
        Assert.All(frames, v => Assert.InRange(v, 0f, 1f));
        Assert.Equal(OnnxAccelerator.Cpu, model.Accelerator);

        Assert.Throws<ArgumentException>(() => model.Run(new float[10], frames, onsets));
        Assert.Throws<ArgumentException>(() => model.Run(new float[BasicPitch.WindowSamples], new float[1], onsets));
        Assert.Throws<ArgumentException>(() => model.Run(new float[BasicPitch.WindowSamples], frames, new float[1]));
    }

    [Fact]
    public void 壊れたファイル_形の違うモデルは_InvalidDataException()
    {
        string broken = Path.Combine(Path.GetTempPath(), $"broken-{Guid.NewGuid():N}.onnx");
        File.WriteAllBytes(broken, [1, 2, 3]);
        try
        {
            Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Open(broken, OnnxComputeOptions.CpuOnly));
        }
        finally
        {
            File.Delete(broken);
        }

        // パート分離のテスト用モデル（入出力の名前が違う）・型だけが違うモデル
        string data = Path.Combine(AppContext.BaseDirectory, "Separation", "TestData");
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Open(Path.Combine(data, "dummy_ok.onnx"), OnnxComputeOptions.CpuOnly));
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Open(Path.Combine(data, "BasicPitch", "bp_double_input.onnx"), OnnxComputeOptions.CpuOnly));
        foreach (string name in new[] { "bp_double_output", "bp_rank2_input", "bp_channels_input", "bp_rank2_output", "bp_frames_output" })
        {
            Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Open(Path.Combine(data, "BasicPitch", name + ".onnx"), OnnxComputeOptions.CpuOnly));
        }
        Assert.Throws<ArgumentException>(() => OnnxBasicPitchModel.Open(" ", OnnxComputeOptions.CpuOnly));
        Assert.Throws<ArgumentNullException>(() => OnnxBasicPitchModel.Open(BasicPitchReferenceTests.ModelPath, null!));
    }

    [Fact]
    public void 入出力の形の確認_条件ごと()
    {
        using var session = new InferenceSession(BasicPitchReferenceTests.ModelPath);
        var inputs = session.InputMetadata;
        var outputs = session.OutputMetadata;
        OnnxBasicPitchModel.Validate(inputs, outputs); // 正しい形

        // 入力がない
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Validate(new Dictionary<string, NodeMetadata>(), outputs));

        // 出力の片方がない
        var onlyNote = outputs.Where(o => o.Key == OnnxBasicPitchModel.NoteOutputName).ToDictionary();
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Validate(inputs, onlyNote));

        // 入力の名前に出力の形を入れる（型は float だが形が違う）
        var wrongInput = new Dictionary<string, NodeMetadata> { [OnnxBasicPitchModel.InputName] = outputs[OnnxBasicPitchModel.NoteOutputName] };
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Validate(wrongInput, outputs));

        // 出力の名前に contour（形が違う）を入れる
        var wrongOutput = new Dictionary<string, NodeMetadata>
        {
            [OnnxBasicPitchModel.NoteOutputName] = outputs["StatefulPartitionedCall:0"],
            [OnnxBasicPitchModel.OnsetOutputName] = outputs[OnnxBasicPitchModel.OnsetOutputName],
        };
        Assert.Throws<InvalidDataException>(() => OnnxBasicPitchModel.Validate(inputs, wrongOutput));
    }
}
