using Microsoft.ML.OnnxRuntime;
using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;

namespace MusicSoftware.Player.Tests.Separation;

/// <summary>
/// GPU が使えないときに CPU へ戻す部品のテスト（Issue #119）。
/// セッションは本物の ONNX Runtime で TestData の小さなモデルを CPU で開き、「どの装置として作ったか」だけを偽る。
/// </summary>
public class OnnxSessionRunnerTests
{
    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "Separation", "TestData", name);

    private static InferenceSession CpuSession() => new(Data("dummy_ok.onnx"));

    /// <summary>装置ごとに作った回数を数え、指定した装置では作れない（例外）ことにする作成処理。</summary>
    private sealed class Creator(params OnnxAccelerator[] failing)
    {
        public List<OnnxAccelerator> Created { get; } = new();
        public List<InferenceSession> Sessions { get; } = new();
        public Exception Failure { get; } = new InvalidOperationException("GPU がありません");

        public InferenceSession Create(OnnxAccelerator accelerator)
        {
            Created.Add(accelerator);
            if (failing.Contains(accelerator))
            {
                throw Failure;
            }

            InferenceSession session = CpuSession();
            Sessions.Add(session);
            return session;
        }
    }

    // ───────────── 開く ─────────────

    [Fact]
    public void はじめの装置で開ければそれを使う()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.DirectML, OnnxAccelerator.Cpu], creator.Create);

        Assert.Equal(OnnxAccelerator.DirectML, runner.Accelerator);
        Assert.False(runner.FellBackToCpu);
        Assert.Null(runner.FallbackReason);
        Assert.Same(creator.Sessions[0], runner.Session);
        Assert.Equal(new[] { OnnxAccelerator.DirectML }, creator.Created);
    }

    [Fact]
    public void GPU_で開けなければ_CPU_で開く()
    {
        var creator = new Creator(OnnxAccelerator.CoreML);
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.CoreML, OnnxAccelerator.Cpu], creator.Create);

        Assert.Equal(OnnxAccelerator.Cpu, runner.Accelerator);
        Assert.True(runner.FellBackToCpu);
        Assert.Same(creator.Failure, runner.FallbackReason);
        Assert.Equal(new[] { OnnxAccelerator.CoreML, OnnxAccelerator.Cpu }, creator.Created);
    }

    [Fact]
    public void CPU_だけならはじめから_CPU()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.Cpu], creator.Create);

        Assert.Equal(OnnxAccelerator.Cpu, runner.Accelerator);
        Assert.False(runner.FellBackToCpu);
    }

    [Fact]
    public void CPU_でも開けなければその例外を投げる()
    {
        var creator = new Creator(OnnxAccelerator.DirectML, OnnxAccelerator.Cpu);

        var ex = Assert.Throws<InvalidOperationException>(() => OnnxSessionRunner.Open([OnnxAccelerator.DirectML, OnnxAccelerator.Cpu], creator.Create));

        Assert.Same(creator.Failure, ex);
        Assert.Equal(new[] { OnnxAccelerator.DirectML, OnnxAccelerator.Cpu }, creator.Created);
    }

    [Fact]
    public void 試す順の誤り()
    {
        var creator = new Creator();

        Assert.Throws<ArgumentNullException>(() => OnnxSessionRunner.Open(null!, creator.Create));
        Assert.Throws<ArgumentNullException>(() => OnnxSessionRunner.Open([OnnxAccelerator.Cpu], null!));
        Assert.Throws<ArgumentException>(() => OnnxSessionRunner.Open([], creator.Create));                          // 空
        Assert.Throws<ArgumentException>(() => OnnxSessionRunner.Open([OnnxAccelerator.DirectML], creator.Create));  // 最後が CPU でない
        Assert.Empty(creator.Created);
    }

    [Fact]
    public void ファイルを開く()
    {
        using OnnxSessionRunner runner = OnnxSessionRunner.OpenFile(Data("dummy_ok.onnx"), OnnxComputeOptions.CpuOnly);
        Assert.Equal(OnnxAccelerator.Cpu, runner.Accelerator);
        Assert.Contains("mix", runner.Session.InputMetadata.Keys);

        // 自動でも、GPU が使えなければ CPU で開ける（Linux は CPU だけ）
        using OnnxSessionRunner auto = OnnxSessionRunner.OpenFile(Data("dummy_ok.onnx"), new OnnxComputeOptions(AiDevice.Auto, AiThreadMode.Background));
        Assert.Contains("mix", auto.Session.InputMetadata.Keys);

        Assert.Throws<ArgumentException>(() => OnnxSessionRunner.OpenFile(" ", OnnxComputeOptions.CpuOnly));
        Assert.Throws<ArgumentNullException>(() => OnnxSessionRunner.OpenFile(Data("dummy_ok.onnx"), null!));
        Assert.Throws<OnnxRuntimeException>(() => OnnxSessionRunner.OpenFile(Data("broken.onnx"), OnnxComputeOptions.CpuOnly));
    }

    // ───────────── 計算 ─────────────

    [Fact]
    public void 計算できればその結果を返す()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.DirectML, OnnxAccelerator.Cpu], creator.Create);

        int result = runner.Run(session => session.InputMetadata.Count);

        Assert.Equal(1, result);
        Assert.Equal(OnnxAccelerator.DirectML, runner.Accelerator);
        Assert.Single(creator.Created);
    }

    [Fact]
    public void GPU_で計算に失敗したら_CPU_に切り替えて同じ計算をやり直す()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.DirectML, OnnxAccelerator.Cpu], creator.Create);
        InferenceSession gpu = runner.Session;
        var failure = new InvalidOperationException("GPU のメモリが足りません");
        var used = new List<InferenceSession>();

        int result = runner.Run(session =>
        {
            used.Add(session);
            return used.Count == 1 ? throw failure : 42;
        });

        Assert.Equal(42, result);
        Assert.Equal(OnnxAccelerator.Cpu, runner.Accelerator);
        Assert.True(runner.FellBackToCpu);
        Assert.Same(failure, runner.FallbackReason);
        Assert.Equal(new[] { OnnxAccelerator.DirectML, OnnxAccelerator.Cpu }, creator.Created);
        Assert.Same(gpu, used[0]);
        Assert.Same(creator.Sessions[1], used[1]);
        Assert.Same(creator.Sessions[1], runner.Session);

        // 戻した後は CPU のまま（もう作り直さない）
        Assert.Equal(7, runner.Run(_ => 7));
        Assert.Equal(2, creator.Created.Count);
    }

    [Fact]
    public void CPU_での計算の失敗はそのまま投げる()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.Cpu], creator.Create);
        var failure = new InvalidOperationException("入力がおかしい");

        var ex = Assert.Throws<InvalidOperationException>(() => runner.Run<int>(_ => throw failure));

        Assert.Same(failure, ex);
        Assert.Single(creator.Created);
        Assert.False(runner.FellBackToCpu);
    }

    [Fact]
    public void 計算の処理が_null_なら例外()
    {
        var creator = new Creator();
        using OnnxSessionRunner runner = OnnxSessionRunner.Open([OnnxAccelerator.Cpu], creator.Create);

        Assert.Throws<ArgumentNullException>(() => runner.Run<int>(null!));
    }
}
