using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;

namespace MusicSoftware.Player.Separation;

/// <summary>AI（パート分離・採譜）の計算に使う装置の選び方。</summary>
public enum AiDevice
{
    /// <summary>自動（Windows は DirectML、Apple シリコンの Mac は CoreML を試し、使えなければ CPU）</summary>
    Auto = 0,

    /// <summary>CPU だけ（これまでどおり）</summary>
    CpuOnly = 1,
}

/// <summary>CPU で計算するときのスレッド数の決め方。</summary>
public enum AiThreadMode
{
    /// <summary>速さ優先（ONNX Runtime の既定＝CPU のコアをすべて使う）</summary>
    Fast = 0,

    /// <summary>ほかの作業優先（コアの半分ほどに抑え、画面や再生が重くならないようにする）</summary>
    Background = 1,
}

/// <summary>実際に計算している装置。</summary>
public enum OnnxAccelerator
{
    /// <summary>CPU</summary>
    Cpu = 0,

    /// <summary>GPU（Windows の DirectML）</summary>
    DirectML = 1,

    /// <summary>GPU（Mac の CoreML。精度を落とさないよう CPU と GPU だけを使う）</summary>
    CoreML = 2,
}

/// <summary>AI の計算のしかた（装置とスレッド数）。設定に保存する。</summary>
/// <param name="Device">装置の選び方</param>
/// <param name="Threads">CPU のスレッド数の決め方</param>
public sealed record OnnxComputeOptions(AiDevice Device = AiDevice.Auto, AiThreadMode Threads = AiThreadMode.Fast)
{
    /// <summary>既定（自動・速さ優先）</summary>
    public static OnnxComputeOptions Default { get; } = new();

    /// <summary>CPU だけ・速さ優先（テストや、GPU を使わせたくないとき）</summary>
    public static OnnxComputeOptions CpuOnly { get; } = new(AiDevice.CpuOnly);
}

/// <summary>装置の選択肢1つ（画面の一覧に出す）。</summary>
/// <param name="Device">装置の選び方</param>
public sealed record AiDeviceOption(AiDevice Device)
{
    /// <summary>画面に出す名前</summary>
    public string Name => OnnxCompute.DisplayName(Device);

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>スレッド数の選択肢1つ（画面の一覧に出す）。</summary>
/// <param name="Mode">スレッド数の決め方</param>
public sealed record AiThreadModeOption(AiThreadMode Mode)
{
    /// <summary>画面に出す名前</summary>
    public string Name => OnnxCompute.DisplayName(Mode);

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// ONNX Runtime の計算のしかたを決める（試す装置の順・スレッド数・セッションの設定）。
/// 音質（計算の精度）は落とさない：DirectML はモデルどおり 32bit で計算し、CoreML は 16bit でしか計算できない Neural Engine を使わず、GPU での低精度の足し合わせも禁止する。
/// </summary>
public static class OnnxCompute
{
    /// <summary>装置の選択肢（画面に出す順）</summary>
    public static IReadOnlyList<AiDevice> Devices { get; } = [AiDevice.Auto, AiDevice.CpuOnly];

    /// <summary>スレッド数の選択肢（画面に出す順）</summary>
    public static IReadOnlyList<AiThreadMode> ThreadModes { get; } = [AiThreadMode.Fast, AiThreadMode.Background];

    /// <summary>装置の選び方の名前</summary>
    public static string DisplayName(AiDevice device) => device switch
    {
        AiDevice.Auto => "自動（GPU が使えれば GPU）",
        AiDevice.CpuOnly => "CPU だけ",
        _ => throw new ArgumentOutOfRangeException(nameof(device)),
    };

    /// <summary>スレッド数の決め方の名前</summary>
    public static string DisplayName(AiThreadMode mode) => mode switch
    {
        AiThreadMode.Fast => "速さ優先",
        AiThreadMode.Background => "ほかの作業優先",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>計算している装置の名前（状態の表示に使う）</summary>
    public static string DisplayName(OnnxAccelerator accelerator) => accelerator switch
    {
        OnnxAccelerator.Cpu => "CPU",
        OnnxAccelerator.DirectML => "GPU（DirectML）",
        OnnxAccelerator.CoreML => "GPU（CoreML）",
        _ => throw new ArgumentOutOfRangeException(nameof(accelerator)),
    };

    /// <summary>
    /// GPU から CPU に戻した理由を、画面に出す短い文にする。
    /// Windows のエラー番号 8007000E（E_OUTOFMEMORY）はメモリ不足。DirectML は、モデルの中の1つの計算が一度に扱える大きさを超えたときもこの番号になる
    /// （HTDemucs の音を組み立て直す処理 ISTFT で起きる。2026-12-12 RTX 4070 SUPER で確認）。
    /// </summary>
    /// <param name="reason">戻した理由の例外</param>
    public static string DescribeFallback(Exception reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return reason.Message.Contains("8007000E", StringComparison.OrdinalIgnoreCase)
            ? "GPU のメモリが足りない、または一度に扱える大きさを超えたため"
            : "GPU の準備や計算に失敗したため";
    }

    /// <summary>
    /// 試す装置の順。最後は必ず CPU（GPU が使えなかったときに戻る先）。
    /// </summary>
    /// <param name="device">装置の選び方</param>
    /// <param name="isWindows">Windows か</param>
    /// <param name="isMacArm64">Apple シリコンの Mac か（Intel Mac は CoreML の効果が小さく ONNX Runtime も古い版なので CPU だけ）</param>
    public static IReadOnlyList<OnnxAccelerator> Plan(AiDevice device, bool isWindows, bool isMacArm64)
    {
        if (device == AiDevice.CpuOnly)
        {
            return [OnnxAccelerator.Cpu];
        }

        if (isWindows)
        {
            return [OnnxAccelerator.DirectML, OnnxAccelerator.Cpu];
        }

        return isMacArm64 ? [OnnxAccelerator.CoreML, OnnxAccelerator.Cpu] : [OnnxAccelerator.Cpu];
    }

    /// <summary>この PC で試す装置の順。</summary>
    public static IReadOnlyList<OnnxAccelerator> PlanForThisMachine(AiDevice device) => Plan(
        device,
        OperatingSystem.IsWindows(),
        OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.Arm64);

    /// <summary>
    /// CPU の計算に使うスレッド数（0 は ONNX Runtime に任せる＝コアをすべて使う）。
    /// ほかの作業優先は論理コアの半分から1つ引いた数（最低 1）。
    /// </summary>
    /// <param name="mode">決め方</param>
    /// <param name="processorCount">論理コアの数</param>
    public static int IntraOpThreads(AiThreadMode mode, int processorCount) =>
        mode == AiThreadMode.Background ? Math.Max(1, (processorCount / 2) - 1) : 0;

    /// <summary>
    /// DirectML で計算するときに必ず入れるセッションの設定。
    /// DirectML の「計算をまとめる」最適化（graph fusion）は HTDemucs でエラーを出さずに誤った結果（CPU との差が 1 万以上）を返すため切る。
    /// 切ると CPU との差は 0.00004 以下になる（2026-12-12 RTX 4070 SUPER での実測）。
    /// </summary>
    public static IReadOnlyDictionary<string, string> DirectMLSessionConfig { get; } = new Dictionary<string, string>
    {
        ["ep.dml.disable_graph_fusion"] = "1",
    };

    /// <summary>
    /// セッションの設定を作る（呼んだ側が Dispose する）。GPU の登録に失敗したら例外（呼んだ側で次の装置を試す）。
    /// </summary>
    /// <param name="accelerator">使う装置</param>
    /// <param name="threads">CPU のスレッド数の決め方（GPU でも GPU が扱えない部分は CPU で計算する）</param>
    /// <param name="processorCount">論理コアの数</param>
    public static SessionOptions CreateSessionOptions(OnnxAccelerator accelerator, AiThreadMode threads, int processorCount)
    {
        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = IntraOpThreads(threads, processorCount),
        };
        try
        {
            switch (accelerator)
            {
                case OnnxAccelerator.DirectML:
                    // DirectML はメモリの使い回しの計画と並列実行に対応しない（ONNX Runtime の決まり）
                    options.EnableMemoryPattern = false;
                    options.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
                    foreach (KeyValuePair<string, string> entry in DirectMLSessionConfig)
                    {
                        options.AddSessionConfigEntry(entry.Key, entry.Value);
                    }

                    options.AppendExecutionProvider_DML(0);
                    break;
                case OnnxAccelerator.CoreML:
                    options.AppendExecutionProvider("CoreML", new Dictionary<string, string>
                    {
                        ["ModelFormat"] = "MLProgram",
                        ["MLComputeUnits"] = "CPUAndGPU",              // Neural Engine（16bit 計算）は使わない
                        ["AllowLowPrecisionAccumulationOnGPU"] = "0",  // GPU でも 32bit で足し合わせる
                    });
                    break;
            }

            return options;
        }
        catch
        {
            options.Dispose();
            throw;
        }
    }
}
