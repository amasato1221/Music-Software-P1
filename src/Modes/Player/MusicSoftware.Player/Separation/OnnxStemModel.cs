using Microsoft.ML.OnnxRuntime;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// ONNX Runtime で動かすパート分離モデル（HTDemucs を ONNX にしたもの）。
/// 入力 "mix" [1, 2, N]（float）→ 出力 "stems" [1, パート数, 2, N]（float）。N は固定。
/// </summary>
public sealed class OnnxStemModel : IStemModel
{
    /// <summary>入力の名前</summary>
    public const string InputName = "mix";

    /// <summary>出力の名前</summary>
    public const string OutputName = "stems";

    private readonly OnnxSessionRunner _runner;
    private readonly float[] _input;
    private readonly long[] _inputShape;
    private readonly string[] _inputNames = [InputName];
    private readonly string[] _outputNames = [OutputName];
    private readonly RunOptions _runOptions = new();

    private OnnxStemModel(OnnxSessionRunner runner, int segmentLength, int stemCount)
    {
        _runner = runner;
        SegmentLength = segmentLength;
        StemCount = stemCount;
        _input = new float[2 * segmentLength];
        _inputShape = [1, 2, segmentLength];
    }

    /// <inheritdoc />
    public int SegmentLength { get; }

    /// <inheritdoc />
    public int StemCount { get; }

    /// <inheritdoc />
    public OnnxAccelerator Accelerator => _runner.Accelerator;

    /// <inheritdoc />
    public Exception? FallbackReason => _runner.FallbackReason;

    /// <summary>
    /// モデルのファイルを開き、入出力の形を確かめる。
    /// </summary>
    /// <param name="path">.onnx ファイル</param>
    /// <param name="expectedStems">期待するパート数（HTDemucs は 4）</param>
    /// <param name="options">計算のしかた（装置・スレッド数）</param>
    /// <exception cref="InvalidDataException">壊れている、または形が違う</exception>
    public static OnnxStemModel Open(string path, int expectedStems, OnnxComputeOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(options);
        OnnxSessionRunner runner;
        try
        {
            runner = OnnxSessionRunner.OpenFile(path, options);
        }
        catch (OnnxRuntimeException ex)
        {
            throw new InvalidDataException("パート分離のモデルを読み込めませんでした（ファイルが壊れている可能性があります）。", ex);
        }

        try
        {
            (int segment, int stems) = Validate(runner.Session.InputMetadata, runner.Session.OutputMetadata);
            if (stems != expectedStems)
            {
                throw new InvalidDataException($"パート分離のモデルのパート数が {stems} です（{expectedStems} のモデルが必要です）。");
            }

            return new OnnxStemModel(runner, segment, stems);
        }
        catch
        {
            runner.Dispose();
            throw;
        }
    }

    /// <summary>入出力の形を確かめ、区間の長さとパート数を返す。</summary>
    internal static (int Segment, int Stems) Validate(
        IReadOnlyDictionary<string, NodeMetadata> inputs,
        IReadOnlyDictionary<string, NodeMetadata> outputs)
    {
        if (!inputs.TryGetValue(InputName, out NodeMetadata? input) || input.ElementType != typeof(float))
        {
            throw new InvalidDataException($"パート分離のモデルに float の入力「{InputName}」がありません。");
        }

        if (!outputs.TryGetValue(OutputName, out NodeMetadata? output) || output.ElementType != typeof(float))
        {
            throw new InvalidDataException($"パート分離のモデルに float の出力「{OutputName}」がありません。");
        }

        int[] inDims = input.Dimensions;
        int[] outDims = output.Dimensions;
        // 入力 [1, 2, N]（N は固定）、出力 [1, パート数, 2, N]
        if (!(inDims.Length == 3 && inDims[1] == 2 && inDims[2] > 0)
            || !(outDims.Length == 4 && outDims[1] > 0 && outDims[2] == 2 && outDims[3] == inDims[2]))
        {
            throw new InvalidDataException(
                $"パート分離のモデルの形が想定と違います（入力 [{string.Join(",", inDims)}]、出力 [{string.Join(",", outDims)}]）。");
        }

        return (inDims[2], outDims[1]);
    }

    /// <inheritdoc />
    public void Run(ReadOnlySpan<float> mix, Span<float> stems)
    {
        if (mix.Length != _input.Length)
        {
            throw new ArgumentException("入力の長さが違います。", nameof(mix));
        }

        if (stems.Length != StemCount * _input.Length)
        {
            throw new ArgumentException("出力先の長さが違います。", nameof(stems));
        }

        mix.CopyTo(_input);
        using OrtValue inputValue = OrtValue.CreateTensorValueFromMemory(_input, _inputShape);
        using IDisposableReadOnlyCollection<OrtValue> results =
            _runner.Run(session => session.Run(_runOptions, _inputNames, [inputValue], _outputNames));
        results[0].GetTensorDataAsSpan<float>().CopyTo(stems);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _runOptions.Dispose();
        _runner.Dispose();
    }
}
