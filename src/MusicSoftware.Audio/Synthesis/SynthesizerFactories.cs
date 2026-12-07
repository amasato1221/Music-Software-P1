using MusicSoftware.Audio.Abstractions;
using NAudio.Wave;

namespace MusicSoftware.Audio.Synthesis;

/// <summary>仮の楽器（サイン波）を作る。</summary>
public sealed class SineSynthesizerFactory : ISynthesizerFactory
{
    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => new SineSynthesizer();
}

/// <summary>
/// ISynthesizerFactory の中継。モードが作られる前に ModeContext へ渡し、
/// シンセのモード（IModeModule）が ISynthesizerFactory も実装していれば、シェルが本物をつなぐ。
/// つながるまでは仮の楽器（サイン波）を返す。
/// </summary>
public sealed class SynthesizerFactoryProxy : ISynthesizerFactory
{
    private readonly ISynthesizerFactory _fallback;

    /// <summary>作成する。</summary>
    public SynthesizerFactoryProxy(ISynthesizerFactory? fallback = null)
    {
        _fallback = fallback ?? new SineSynthesizerFactory();
    }

    /// <summary>本物の作成元（未設定なら null）</summary>
    public ISynthesizerFactory? Target { get; set; }

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => (Target ?? _fallback).Create(presetName);
}

/// <summary>
/// 複数の楽器の作成元（シンセ・サンプラーなど）を1つにまとめる。
/// 音色の一覧は全作成元の音色をつなげたもの。音色名を持つ作成元の楽器で鳴らし、
/// どの作成元も持たない音色名（null を含む）は最初の作成元に任せる。
/// </summary>
public sealed class CombinedSynthesizerFactory : ISynthesizerFactory
{
    private readonly IReadOnlyList<ISynthesizerFactory> _sources;

    /// <summary>作成する。</summary>
    /// <param name="sources">作成元（1つ以上。先頭が既定）</param>
    public CombinedSynthesizerFactory(IReadOnlyList<ISynthesizerFactory> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count == 0)
        {
            throw new ArgumentException("作成元を1つ以上指定してください。", nameof(sources));
        }

        _sources = sources.ToArray();
    }

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null) => new CombinedSynthesizer(_sources, presetName);
}

/// <summary>
/// <see cref="CombinedSynthesizerFactory"/> が作る楽器。音色を切り替えると、中の楽器を作成元ごと入れ替える。
/// 出力の形式は最初に作った楽器のもの（シンセ・サンプラーとも 48kHz・ステレオ・float）。
/// </summary>
internal sealed class CombinedSynthesizer : ISynthesizer
{
    private readonly IReadOnlyList<ISynthesizerFactory> _sources;
    private readonly object _lock = new();
    private ISynthesizer _inner;
    private ISynthesizerFactory _innerSource;
    private bool _disposed;

    public CombinedSynthesizer(IReadOnlyList<ISynthesizerFactory> sources, string? presetName)
    {
        _sources = sources;
        _innerSource = FindSource(presetName);
        _inner = _innerSource.Create(presetName);
        WaveFormat = _inner.WaveFormat;
    }

    public WaveFormat WaveFormat { get; }

    public IReadOnlyList<string> PresetNames
    {
        get
        {
            // 作成元ごとの一覧は、その時点の楽器から取る（サンプラーのキットは後から増えるため毎回取り直す）
            var names = new List<string>();
            foreach (ISynthesizerFactory source in _sources)
            {
                names.AddRange(NamesOf(source));
            }

            return names;
        }
    }

    public string PresetName
    {
        get
        {
            lock (_lock)
            {
                return _inner.PresetName;
            }
        }
    }

    public void NoteOn(int note, float velocity) => Current.NoteOn(note, velocity);

    public void NoteOff(int note) => Current.NoteOff(note);

    public void AllNotesOff() => Current.AllNotesOff();

    public void SetPitchBend(float semitones) => Current.SetPitchBend(semitones);

    public void SetControl(int controller, float value) => Current.SetControl(controller, value);

    public void LoadPreset(string presetName)
    {
        ISynthesizerFactory source = FindSource(presetName);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (ReferenceEquals(source, _innerSource))
            {
                _inner.LoadPreset(presetName);
                return;
            }

            ISynthesizer old = _inner;
            _inner = source.Create(presetName);
            _innerSource = source;
            old.Dispose();
        }
    }

    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                buffer.Clear();
                return buffer.Length;
            }

            return _inner.Read(buffer);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _inner.Dispose();
        }
    }

    private ISynthesizer Current
    {
        get
        {
            lock (_lock)
            {
                return _inner;
            }
        }
    }

    private static IReadOnlyList<string> NamesOf(ISynthesizerFactory source)
    {
        using ISynthesizer probe = source.Create();
        return probe.PresetNames.ToArray();
    }

    private ISynthesizerFactory FindSource(string? presetName)
    {
        if (presetName is not null)
        {
            foreach (ISynthesizerFactory source in _sources)
            {
                if (NamesOf(source).Contains(presetName))
                {
                    return source;
                }
            }
        }

        return _sources[0];
    }
}
