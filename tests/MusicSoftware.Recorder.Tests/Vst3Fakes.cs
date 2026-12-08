using MusicSoftware.Recorder.Effects.Plugins;

namespace MusicSoftware.Recorder.Tests;

/// <summary>テスト用の VST3 プラグイン（音量を Gain 倍にする。チャンネル数や失敗を指定できる）。</summary>
public sealed class FakeVst3Instance : IVst3PluginInstance
{
    public string Name { get; set; } = "Fake";
    public string ClassId { get; set; } = "CLASS-1";
    public int SampleRate { get; set; } = 48000;
    public int MaxBlockFrames { get; set; } = 4096;
    public int InputChannels { get; set; } = 2;
    public int OutputChannels { get; set; } = 2;
    public double TailSeconds { get; set; }
    public float Gain { get; set; } = 0.5f;
    public Exception? ProcessError { get; set; }
    public Exception? SaveError { get; set; }
    public Exception? LoadStateError { get; set; }
    public byte[] State { get; set; } = [1, 2, 3];
    public byte[]? LoadedState { get; private set; }
    public List<int> ProcessedFrames { get; } = new();
    public bool Disposed { get; private set; }

    public void Process(ReadOnlySpan<float> input, Span<float> output, int frames)
    {
        if (ProcessError is not null)
        {
            throw ProcessError;
        }

        ProcessedFrames.Add(frames);
        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < OutputChannels; c++)
            {
                output[f * OutputChannels + c] = input[f * InputChannels + Math.Min(c, InputChannels - 1)] * Gain;
            }
        }
    }

    public byte[] SaveState() => SaveError is null ? State : throw SaveError;

    public void LoadState(byte[] state)
    {
        if (LoadStateError is not null)
        {
            throw LoadStateError;
        }

        LoadedState = state;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>テスト用の VST3 ホスト。</summary>
public sealed class FakeVst3Host : IVst3Host
{
    public bool IsAvailable { get; set; } = true;
    public List<Vst3PluginInfo> Installed { get; } = new();
    public Exception? ScanError { get; set; }
    public int ScanCount { get; private set; }
    public Exception? LoadError { get; set; }
    public List<(string Path, string? ClassId, int SampleRate, int MaxBlock)> Loads { get; } = new();
    public List<FakeVst3Instance> Created { get; } = new();

    /// <summary>作るプラグインの設定を変えたいとき</summary>
    public Action<FakeVst3Instance>? Configure { get; set; }

    public bool EditorResult { get; set; } = true;
    public Exception? EditorError { get; set; }
    public List<(IVst3PluginInstance Instance, string Title)> Editors { get; } = new();

    public IReadOnlyList<Vst3PluginInfo> Scan()
    {
        ScanCount++;
        return ScanError is null ? Installed.ToList() : throw ScanError;
    }

    public IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames)
    {
        Loads.Add((path, classId, sampleRate, maxBlockFrames));
        if (LoadError is not null)
        {
            throw LoadError;
        }

        var instance = new FakeVst3Instance { SampleRate = sampleRate, Name = Path.GetFileNameWithoutExtension(path) };
        Configure?.Invoke(instance);
        Created.Add(instance);
        return instance;
    }

    public bool ShowEditor(IVst3PluginInstance instance, string title)
    {
        if (EditorError is not null)
        {
            throw EditorError;
        }

        Editors.Add((instance, title));
        return EditorResult;
    }
}
