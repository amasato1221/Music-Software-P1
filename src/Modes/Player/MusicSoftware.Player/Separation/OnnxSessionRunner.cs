using Microsoft.ML.OnnxRuntime;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// ONNX Runtime のセッションを、試す装置の順に開いて持つ。GPU で開けない・計算に失敗したときは CPU に戻す
/// （戻した後は同じ入力をもう一度 CPU で計算するので、結果は CPU だけのときと同じになる）。
/// </summary>
public sealed class OnnxSessionRunner : IDisposable
{
    private readonly Func<OnnxAccelerator, InferenceSession> _create;
    private InferenceSession _session;

    private OnnxSessionRunner(InferenceSession session, OnnxAccelerator accelerator, Func<OnnxAccelerator, InferenceSession> create)
    {
        _session = session;
        Accelerator = accelerator;
        _create = create;
    }

    /// <summary>今計算に使っている装置</summary>
    public OnnxAccelerator Accelerator { get; private set; }

    /// <summary>GPU から CPU に戻したか（開くとき・計算のときのどちらでも）</summary>
    public bool FellBackToCpu => FallbackReason is not null;

    /// <summary>GPU から CPU に戻した理由（戻していなければ null。記録に残す）</summary>
    public Exception? FallbackReason { get; private set; }

    /// <summary>開いているセッション（入出力の形を確かめるのに使う）</summary>
    public InferenceSession Session => _session;

    /// <summary>
    /// モデルのファイルを、この PC で試す装置の順に開く。
    /// </summary>
    /// <param name="path">.onnx ファイル</param>
    /// <param name="options">計算のしかた</param>
    /// <exception cref="OnnxRuntimeException">CPU でも開けない（壊れたファイルなど）</exception>
    public static OnnxSessionRunner OpenFile(string path, OnnxComputeOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(options);
        int processors = Environment.ProcessorCount;
        return Open(OnnxCompute.PlanForThisMachine(options.Device), accelerator =>
        {
            using SessionOptions sessionOptions = OnnxCompute.CreateSessionOptions(accelerator, options.Threads, processors);
            return new InferenceSession(path, sessionOptions);
        });
    }

    /// <summary>
    /// 試す順に開く。最後の装置（CPU）で開けなければ、その例外をそのまま投げる。
    /// </summary>
    /// <param name="plan">試す装置の順（最後は CPU）</param>
    /// <param name="create">装置を指定してセッションを作る処理</param>
    internal static OnnxSessionRunner Open(IReadOnlyList<OnnxAccelerator> plan, Func<OnnxAccelerator, InferenceSession> create)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(create);
        if (plan.Count == 0 || plan[^1] != OnnxAccelerator.Cpu)
        {
            throw new ArgumentException("試す装置の最後は CPU にしてください。", nameof(plan));
        }

        Exception? reason = null;
        for (int i = 0; ; i++)
        {
            OnnxAccelerator accelerator = plan[i];
            try
            {
                return new OnnxSessionRunner(create(accelerator), accelerator, create) { FallbackReason = reason };
            }
            catch (Exception ex) when (accelerator != OnnxAccelerator.Cpu)
            {
                // GPU が無い・ドライバーが古い・この版の ONNX Runtime に GPU の部品が無いなど。次（最後は CPU）を試す
                reason = ex;
            }
        }
    }

    /// <summary>
    /// 計算する。GPU で失敗したら CPU のセッションに切り替えて、同じ計算をもう一度行う。CPU での失敗はそのまま投げる。
    /// </summary>
    /// <param name="run">セッションを使った計算</param>
    /// <returns>計算の結果</returns>
    public T Run<T>(Func<InferenceSession, T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            return run(_session);
        }
        catch (Exception ex) when (Accelerator != OnnxAccelerator.Cpu)
        {
            InferenceSession cpu = _create(OnnxAccelerator.Cpu);
            _session.Dispose();
            _session = cpu;
            Accelerator = OnnxAccelerator.Cpu;
            FallbackReason = ex;
            return run(_session);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _session.Dispose();
}
