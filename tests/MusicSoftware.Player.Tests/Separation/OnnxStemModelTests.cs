using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>
/// ONNX Runtime で動かすモデルのテスト。TestData の小さなモデル（make_dummy_models.py で作成）を本物の ONNX Runtime で開く。
/// </summary>
public class OnnxStemModelTests
{
    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "Separation", "TestData", name);

    [Fact]
    public void 正しい形のモデルを開いて区間を分離できる()
    {
        using OnnxStemModel model = OnnxStemModel.Open(Data("dummy_ok.onnx"), 4, OnnxComputeOptions.CpuOnly);

        Assert.Equal(1024, model.SegmentLength);
        Assert.Equal(4, model.StemCount);
        Assert.Equal(OnnxAccelerator.Cpu, model.Accelerator);
        Assert.Null(model.FallbackReason);

        var mix = new float[2 * 1024];
        for (int i = 0; i < mix.Length; i++)
        {
            mix[i] = i < 1024 ? 1f : -0.5f;   // 左 1、右 -0.5
        }

        var stems = new float[4 * 2 * 1024];
        model.Run(mix, stems);

        for (int s = 0; s < 4; s++)
        {
            float k = 0.1f * (s + 1);
            Assert.Equal(1f * k, stems[s * 2048], 5);            // 左の先頭
            Assert.Equal(-0.5f * k, stems[s * 2048 + 1024], 5);  // 右の先頭
            Assert.Equal(-0.5f * k, stems[s * 2048 + 2047], 5);  // 右の末尾
        }

        // 2回目も同じ入力の配列を使い回して動く
        model.Run(mix, stems);
        Assert.Equal(0.4f, stems[3 * 2048], 5);
    }

    [Fact]
    public void 自動でもこの_PC_で動く装置で同じ結果になる()
    {
        // Windows は DirectML、Apple シリコンの Mac は CoreML を試し、使えなければ CPU（Linux は CPU）
        using OnnxStemModel model = OnnxStemModel.Open(Data("dummy_ok.onnx"), 4, new OnnxComputeOptions(AiDevice.Auto, AiThreadMode.Background));
        var mix = Enumerable.Repeat(1f, 2 * 1024).ToArray();
        var stems = new float[4 * 2 * 1024];

        model.Run(mix, stems);

        Assert.Equal(0.1f, stems[0], 5);
        Assert.Equal(0.4f, stems[3 * 2048 + 2047], 5);
        Assert.Contains(model.Accelerator, OnnxCompute.PlanForThisMachine(AiDevice.Auto));
    }

    [Fact]
    public void 計算のしかたが_null_なら例外() =>
        Assert.Throws<ArgumentNullException>(() => OnnxStemModel.Open(Data("dummy_ok.onnx"), 4, null!));

    [Fact]
    public void 入力や出力先の長さが違えば例外()
    {
        using OnnxStemModel model = OnnxStemModel.Open(Data("dummy_ok.onnx"), 4, OnnxComputeOptions.CpuOnly);

        Assert.Throws<ArgumentException>(() => model.Run(new float[10], new float[4 * 2 * 1024]));
        Assert.Throws<ArgumentException>(() => model.Run(new float[2 * 1024], new float[10]));
    }

    [Fact]
    public void 壊れたファイルは開けない()
    {
        var ex = Assert.Throws<InvalidDataException>(() => OnnxStemModel.Open(Data("broken.onnx"), 4, OnnxComputeOptions.CpuOnly));
        Assert.Contains("壊れている", ex.Message);
    }

    [Fact]
    public void パート数が期待と違えば開けない()
    {
        var ex = Assert.Throws<InvalidDataException>(() => OnnxStemModel.Open(Data("dummy_3stems.onnx"), 4, OnnxComputeOptions.CpuOnly));
        Assert.Contains("パート数が 3", ex.Message);

        // 期待が 3 なら開ける
        using OnnxStemModel model = OnnxStemModel.Open(Data("dummy_3stems.onnx"), 3, OnnxComputeOptions.CpuOnly);
        Assert.Equal(3, model.StemCount);
    }

    [Theory]
    [InlineData("dummy_noinput.onnx", "入力")]       // 入力 mix がない
    [InlineData("dummy_doubleinput.onnx", "入力")]   // 入力が float でない
    [InlineData("dummy_nooutput.onnx", "出力")]      // 出力 stems がない
    [InlineData("dummy_doubleoutput.onnx", "出力")]  // 出力が float でない
    [InlineData("dummy_rank2input.onnx", "形")]      // 入力の次元数が 3 でない
    [InlineData("dummy_mono.onnx", "形")]            // 入力が 2ch でない
    [InlineData("dummy_dynamic.onnx", "形")]         // 入力の長さが決まっていない（-1）
    [InlineData("dummy_rank3output.onnx", "形")]     // 出力の次元数が 4 でない
    [InlineData("dummy_0stems.onnx", "形")]          // 出力のパート数が 0
    [InlineData("dummy_monooutput.onnx", "形")]      // 出力が 2ch でない
    [InlineData("dummy_lenmismatch.onnx", "形")]     // 出力の長さが入力と違う
    public void 入出力の形が違うモデルは開けない(string file, string word)
    {
        var ex = Assert.Throws<InvalidDataException>(() => OnnxStemModel.Open(Data(file), 4, OnnxComputeOptions.CpuOnly));
        Assert.Contains(word, ex.Message);
    }

    [Fact]
    public void パスが空なら例外()
    {
        Assert.Throws<ArgumentException>(() => OnnxStemModel.Open(" ", 4, OnnxComputeOptions.CpuOnly));
    }
}
