using MusicSoftware.Audio.Plugins;

// このファイルは複数のテストプロジェクトから参照する（各 csproj の Compile Include）。

namespace MusicSoftware.Tests.Fakes;

/// <summary>
/// テスト用の VST3 プラグイン（音量を Gain 倍にする。チャンネル数や失敗を指定できる）。
/// 楽器として使うときは、受け取ったノートなどを Events に記録し、鳴っている音があれば出力を ToneLevel にする。
/// </summary>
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
    public Vst3PluginKind Kind { get; set; } = Vst3PluginKind.Effect;
    public List<string> Events { get; } = new();
    public HashSet<int> Sounding { get; } = new();
    public float ToneLevel { get; set; } = 0.25f;
    public Exception? NoteError { get; set; }

    public void Process(ReadOnlySpan<float> input, Span<float> output, int frames)
    {
        if (ProcessError is not null)
        {
            throw ProcessError;
        }

        ProcessedFrames.Add(frames);
        if (Kind == Vst3PluginKind.Instrument)
        {
            Assert.Equal(frames * InputChannels, input.Length);
            output[..(frames * OutputChannels)].Fill(Sounding.Count > 0 ? ToneLevel : 0f);
            return;
        }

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

    public void NoteOn(int note, float velocity) => Record($"on {note} {velocity:0.###}", () => Sounding.Add(note));

    public void NoteOff(int note) => Record($"off {note}", () => Sounding.Remove(note));

    public void ControlChange(int controller, double value) => Record($"cc {controller} {value:0.###}", null);

    public void PitchBend(double normalized) => Record($"bend {normalized:0.###}", null);

    public void Dispose() => Disposed = true;

    private void Record(string text, Action? apply)
    {
        if (NoteError is not null)
        {
            throw NoteError;
        }

        Events.Add(text);
        apply?.Invoke();
    }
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
    public List<Vst3PluginKind> LoadKinds { get; } = new();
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

    public IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames, Vst3PluginKind kind = Vst3PluginKind.Effect)
    {
        Loads.Add((path, classId, sampleRate, maxBlockFrames));
        LoadKinds.Add(kind);
        if (LoadError is not null)
        {
            throw LoadError;
        }

        var instance = new FakeVst3Instance
        {
            SampleRate = sampleRate,
            Name = Path.GetFileNameWithoutExtension(path),
            Kind = kind,
            InputChannels = kind == Vst3PluginKind.Instrument ? 0 : 2,
        };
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
