using Microsoft.ML.OnnxRuntime;
using MusicSoftware.Audio.Separation;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// ONNX Runtime で動かす Basic Pitch（nmp.onnx）。
/// 入力 "serving_default_input_2:0" [n, 43844, 1] → 出力 note "StatefulPartitionedCall:1"・onset ":2" [n, 172, 88]、contour ":0" [n, 172, 264]（使わない）。
/// </summary>
public sealed class OnnxBasicPitchModel : INotePosteriorModel
{
    /// <summary>入力の名前</summary>
    public const string InputName = "serving_default_input_2:0";

    /// <summary>音が鳴っている確からしさの出力の名前</summary>
    public const string NoteOutputName = "StatefulPartitionedCall:1";

    /// <summary>音の出だしの確からしさの出力の名前</summary>
    public const string OnsetOutputName = "StatefulPartitionedCall:2";

    private readonly OnnxSessionRunner _runner;
    private readonly float[] _input = new float[BasicPitch.WindowSamples];
    private readonly long[] _inputShape = [1, BasicPitch.WindowSamples, 1];
    private readonly string[] _inputNames = [InputName];
    private readonly string[] _outputNames = [NoteOutputName, OnsetOutputName];
    private readonly RunOptions _runOptions = new();

    private OnnxBasicPitchModel(OnnxSessionRunner runner)
    {
        _runner = runner;
    }

    /// <summary>今計算に使っている装置</summary>
    public OnnxAccelerator Accelerator => _runner.Accelerator;

    /// <summary>モデルのファイルを開き、入出力の形を確かめる。</summary>
    /// <param name="path">.onnx ファイル</param>
    /// <param name="options">計算のしかた（装置・スレッド数）</param>
    /// <exception cref="InvalidDataException">壊れている、または形が違う</exception>
    public static OnnxBasicPitchModel Open(string path, OnnxComputeOptions options)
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
            throw new InvalidDataException("採譜のモデルを読み込めませんでした（ファイルが壊れている可能性があります）。", ex);
        }

        try
        {
            Validate(runner.Session.InputMetadata, runner.Session.OutputMetadata);
            return new OnnxBasicPitchModel(runner);
        }
        catch
        {
            runner.Dispose();
            throw;
        }
    }

    /// <summary>入出力の形を確かめる。</summary>
    internal static void Validate(IReadOnlyDictionary<string, NodeMetadata> inputs, IReadOnlyDictionary<string, NodeMetadata> outputs)
    {
        if (!inputs.TryGetValue(InputName, out NodeMetadata? input)
            || input.ElementType != typeof(float)
            || input.Dimensions is not [_, BasicPitch.WindowSamples, 1])
        {
            throw new InvalidDataException("採譜のモデルの入力が想定と違います。");
        }

        foreach (string name in new[] { NoteOutputName, OnsetOutputName })
        {
            if (!outputs.TryGetValue(name, out NodeMetadata? output)
                || output.ElementType != typeof(float)
                || output.Dimensions is not [_, BasicPitch.WindowFrames, BasicPitch.PitchCount])
            {
                throw new InvalidDataException("採譜のモデルの出力が想定と違います。");
            }
        }
    }

    /// <inheritdoc />
    public void Run(ReadOnlySpan<float> window, Span<float> frames, Span<float> onsets)
    {
        const int size = BasicPitch.WindowFrames * BasicPitch.PitchCount;
        if (window.Length != _input.Length)
        {
            throw new ArgumentException("入力の長さが違います。", nameof(window));
        }

        if (frames.Length != size || onsets.Length != size)
        {
            throw new ArgumentException("出力先の長さが違います。");
        }

        window.CopyTo(_input);
        using OrtValue inputValue = OrtValue.CreateTensorValueFromMemory(_input, _inputShape);
        using IDisposableReadOnlyCollection<OrtValue> results =
            _runner.Run(session => session.Run(_runOptions, _inputNames, [inputValue], _outputNames));
        results[0].GetTensorDataAsSpan<float>().CopyTo(frames);
        results[1].GetTensorDataAsSpan<float>().CopyTo(onsets);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _runOptions.Dispose();
        _runner.Dispose();
    }
}
