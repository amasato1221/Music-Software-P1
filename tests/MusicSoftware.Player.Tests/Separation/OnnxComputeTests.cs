using Microsoft.ML.OnnxRuntime;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>
/// AI の計算のしかた（装置・スレッド数）のテスト（Issue #119）。
/// </summary>
public class OnnxComputeTests
{
    // ───────────── 名前 ─────────────

    [Theory]
    [InlineData(AiDevice.Auto, "自動（GPU が使えれば GPU）")]
    [InlineData(AiDevice.CpuOnly, "CPU だけ")]
    public void 装置の選び方の名前(AiDevice device, string expected)
    {
        Assert.Equal(expected, OnnxCompute.DisplayName(device));
        Assert.Equal(expected, new AiDeviceOption(device).Name);
        Assert.Equal(expected, new AiDeviceOption(device).ToString());
    }

    [Theory]
    [InlineData(AiThreadMode.Fast, "速さ優先")]
    [InlineData(AiThreadMode.Background, "ほかの作業優先")]
    public void スレッド数の決め方の名前(AiThreadMode mode, string expected)
    {
        Assert.Equal(expected, OnnxCompute.DisplayName(mode));
        Assert.Equal(expected, new AiThreadModeOption(mode).Name);
        Assert.Equal(expected, new AiThreadModeOption(mode).ToString());
    }

    [Theory]
    [InlineData(OnnxAccelerator.Cpu, "CPU")]
    [InlineData(OnnxAccelerator.DirectML, "GPU（DirectML）")]
    [InlineData(OnnxAccelerator.CoreML, "GPU（CoreML）")]
    public void 計算している装置の名前(OnnxAccelerator accelerator, string expected) =>
        Assert.Equal(expected, OnnxCompute.DisplayName(accelerator));

    [Fact]
    public void 知らない値の名前は例外()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OnnxCompute.DisplayName((AiDevice)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnnxCompute.DisplayName((AiThreadMode)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnnxCompute.DisplayName((OnnxAccelerator)9));
    }

    [Fact]
    public void 選択肢と既定()
    {
        Assert.Equal(new[] { AiDevice.Auto, AiDevice.CpuOnly }, OnnxCompute.Devices);
        Assert.Equal(new[] { AiThreadMode.Fast, AiThreadMode.Background }, OnnxCompute.ThreadModes);
        Assert.Equal(new OnnxComputeOptions(AiDevice.Auto, AiThreadMode.Fast), OnnxComputeOptions.Default);
        Assert.Equal(new OnnxComputeOptions(AiDevice.CpuOnly, AiThreadMode.Fast), OnnxComputeOptions.CpuOnly);
        Assert.Equal(OnnxComputeOptions.Default, new OnnxComputeOptions());
    }

    // ───────────── 試す装置の順（複数条件網羅：CPU だけか × Windows か × Apple シリコンの Mac か） ─────────────

    [Theory]
    [InlineData(AiDevice.CpuOnly, true, true, "Cpu")]
    [InlineData(AiDevice.CpuOnly, true, false, "Cpu")]
    [InlineData(AiDevice.CpuOnly, false, true, "Cpu")]
    [InlineData(AiDevice.CpuOnly, false, false, "Cpu")]
    [InlineData(AiDevice.Auto, true, true, "DirectML,Cpu")]   // 起こりえない組み合わせだが Windows を優先する
    [InlineData(AiDevice.Auto, true, false, "DirectML,Cpu")]
    [InlineData(AiDevice.Auto, false, true, "CoreML,Cpu")]
    [InlineData(AiDevice.Auto, false, false, "Cpu")]          // Intel Mac・Linux
    public void 試す装置の順は最後が必ずCPU(AiDevice device, bool windows, bool macArm, string expected)
    {
        IReadOnlyList<OnnxAccelerator> plan = OnnxCompute.Plan(device, windows, macArm);

        Assert.Equal(expected, string.Join(",", plan));
        Assert.Equal(OnnxAccelerator.Cpu, plan[^1]);
    }

    [Fact]
    public void この_PC_の試す順()
    {
        Assert.Equal(new[] { OnnxAccelerator.Cpu }, OnnxCompute.PlanForThisMachine(AiDevice.CpuOnly));
        IReadOnlyList<OnnxAccelerator> auto = OnnxCompute.PlanForThisMachine(AiDevice.Auto);
        Assert.Equal(OnnxAccelerator.Cpu, auto[^1]);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(OnnxAccelerator.DirectML, auto[0]);
        }
        else if (OperatingSystem.IsLinux())
        {
            Assert.Single(auto);
        }
    }

    // ───────────── スレッド数 ─────────────

    [Theory]
    [InlineData(AiThreadMode.Fast, 1, 0)]
    [InlineData(AiThreadMode.Fast, 16, 0)]          // 速さ優先は ONNX Runtime に任せる（0）
    [InlineData(AiThreadMode.Background, 1, 1)]     // 最低 1
    [InlineData(AiThreadMode.Background, 2, 1)]
    [InlineData(AiThreadMode.Background, 4, 1)]     // 半分 2 − 1 = 1
    [InlineData(AiThreadMode.Background, 5, 1)]
    [InlineData(AiThreadMode.Background, 6, 2)]
    [InlineData(AiThreadMode.Background, 8, 3)]
    [InlineData(AiThreadMode.Background, 16, 7)]
    public void ほかの作業優先は論理コアの半分から1つ引く(AiThreadMode mode, int processors, int expected) =>
        Assert.Equal(expected, OnnxCompute.IntraOpThreads(mode, processors));

    // ───────────── セッションの設定 ─────────────

    [Theory]
    [InlineData(AiThreadMode.Fast, 0)]
    [InlineData(AiThreadMode.Background, 3)]
    public void CPU_の設定はスレッド数だけ決める(AiThreadMode mode, int expected)
    {
        using SessionOptions options = OnnxCompute.CreateSessionOptions(OnnxAccelerator.Cpu, mode, 8);

        Assert.Equal(expected, options.IntraOpNumThreads);
        Assert.Equal(GraphOptimizationLevel.ORT_ENABLE_ALL, options.GraphOptimizationLevel);
        Assert.True(options.EnableMemoryPattern);
        Assert.Equal(ExecutionMode.ORT_SEQUENTIAL, options.ExecutionMode);
    }

    [Fact]
    public void DirectML_は_GPU_のある_Windows_だけで登録できメモリの計画を切る()
    {
        if (OperatingSystem.IsWindows())
        {
            SessionOptions options;
            try
            {
                options = OnnxCompute.CreateSessionOptions(OnnxAccelerator.DirectML, AiThreadMode.Background, 8);
            }
            catch (OnnxRuntimeException)
            {
                // GPU（Direct3D 12 の機器）が無い Windows（CI の仮想マシンなど）では登録できない。呼んだ側で CPU に戻す
                return;
            }

            using (options)
            {
                Assert.False(options.EnableMemoryPattern);
                Assert.Equal(ExecutionMode.ORT_SEQUENTIAL, options.ExecutionMode);
                Assert.Equal(3, options.IntraOpNumThreads);
            }
        }
        else
        {
            // Mac・Linux の ONNX Runtime には DirectML が入っていない（呼んだ側で CPU に戻す）
            Assert.ThrowsAny<Exception>(() => OnnxCompute.CreateSessionOptions(OnnxAccelerator.DirectML, AiThreadMode.Fast, 8));
        }
    }

    [Fact]
    public void DirectML_では計算をまとめる最適化を必ず切る()
    {
        // 切らないと HTDemucs の結果がエラーなしで壊れる（音質を落とさない条件）
        Assert.Equal("1", OnnxCompute.DirectMLSessionConfig["ep.dml.disable_graph_fusion"]);
        Assert.Single(OnnxCompute.DirectMLSessionConfig);
    }

    [Fact]
    public void CoreML_は_Mac_だけで登録できる()
    {
        if (OperatingSystem.IsMacOS()
            && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.Arm64)
        {
            return;   // Intel Mac は CoreML を使わない（試す順に入らない）ので確かめない
        }

        if (OperatingSystem.IsMacOS())
        {
            using SessionOptions options = OnnxCompute.CreateSessionOptions(OnnxAccelerator.CoreML, AiThreadMode.Fast, 8);
            Assert.Equal(0, options.IntraOpNumThreads);
        }
        else
        {
            Assert.ThrowsAny<Exception>(() => OnnxCompute.CreateSessionOptions(OnnxAccelerator.CoreML, AiThreadMode.Fast, 8));
        }
    }

    // ───────────── 設定ファイルからの読み込み（複数条件網羅：装置が正しい値か × スレッドが正しい値か） ─────────────

    [Theory]
    [InlineData(AiDevice.CpuOnly, AiThreadMode.Background, AiDevice.CpuOnly, AiThreadMode.Background)]
    [InlineData(AiDevice.CpuOnly, (AiThreadMode)9, AiDevice.CpuOnly, AiThreadMode.Fast)]
    [InlineData((AiDevice)9, AiThreadMode.Background, AiDevice.Auto, AiThreadMode.Background)]
    [InlineData((AiDevice)9, (AiThreadMode)9, AiDevice.Auto, AiThreadMode.Fast)]
    public void 設定のおかしな値は既定に戻す(AiDevice device, AiThreadMode threads, AiDevice expectedDevice, AiThreadMode expectedThreads)
    {
        var settings = new StemSeparationSettings { Device = device, Threads = threads };

        Assert.Equal(new OnnxComputeOptions(expectedDevice, expectedThreads), settings.ToComputeOptions());
    }

    [Fact]
    public void 設定の既定は自動と速さ優先()
    {
        var settings = new StemSeparationSettings();

        Assert.Equal(OnnxComputeOptions.Default, settings.ToComputeOptions());
    }
}
