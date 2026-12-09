using MusicSoftware.Audio.Effects;

namespace MusicSoftware.Audio.Plugins;

/// <summary>
/// VST3 プラグインをエフェクトチェーンの1つとして使う（TONE3000 プラグインなど）。
/// プラグインの読み込みは UI スレッドで EnsureLoaded を呼んで行い、音声スレッドの Process は読み込み済みのものを使うだけにする。
/// 読み込めていない・サンプリング周波数が合わない・処理中にエラーが起きたときは音を素通しする（モニターを止めない）。
/// </summary>
public sealed class Vst3Effect : EffectBase, IDisposable
{
    /// <summary>種類のID</summary>
    public const string Id = "vst3";

    /// <summary>1回にプラグインへ渡す最大のフレーム数</summary>
    public const int MaxBlockFrames = 4096;

    /// <summary>余韻として扱う最大の長さ（秒）。終わらないプラグインでもファイル処理が終わるようにする。</summary>
    public const double MaxTailSeconds = 10;

    private const int MaxPluginChannels = 2;

    private readonly object _gate = new();
    private readonly IVst3Host _host;
    private readonly float[] _input = new float[MaxBlockFrames * MaxPluginChannels];
    private readonly float[] _output = new float[MaxBlockFrames * MaxPluginChannels];
    private IVst3PluginInstance? _instance;
    private byte[]? _state;
    private volatile string? _error;
    private bool _faulted;
    private bool _disposed;

    /// <summary>作成する（まだ読み込まない）。</summary>
    /// <param name="host">読み込みに使うホスト</param>
    /// <param name="pluginPath">.vst3 の場所</param>
    /// <param name="classId">プラグインの種類のID（不明なら null）</param>
    /// <param name="displayName">表示名（空ならファイル名）</param>
    /// <param name="state">保存しておいたプラグインの設定（なければ null）</param>
    public Vst3Effect(IVst3Host host, string pluginPath, string? classId, string? displayName, byte[]? state)
        : base(Id, DisplayNameOf(pluginPath, displayName))
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        PluginPath = pluginPath;
        ClassId = classId;
        _state = state;
    }

    /// <summary>.vst3 の場所</summary>
    public string PluginPath { get; }

    /// <summary>プラグインの種類のID（読み込むと確定する）</summary>
    public string? ClassId { get; private set; }

    /// <summary>読み込み済みか</summary>
    public bool IsLoaded => _instance is not null;

    /// <summary>読み込んだプラグイン（未読み込みなら null）。画面を開くときに使う。</summary>
    public IVst3PluginInstance? Instance => _instance;

    /// <summary>最後に起きた問題（読み込めない、設定を戻せない、処理中のエラーなど）。問題がなければ null。</summary>
    public string? LastError => _error;

    /// <inheritdoc />
    public override double TailSeconds
    {
        get
        {
            double tail = _instance?.TailSeconds ?? 0;
            return double.IsNaN(tail) ? 0 : Math.Clamp(tail, 0, MaxTailSeconds);
        }
    }

    /// <summary>
    /// 指定のサンプリング周波数で読み込む（UI スレッドから呼ぶ）。読み込み済みで周波数が同じなら何もしない。
    /// 周波数が違うときは設定を引き継いで読み込み直す。読み込めなければ false（理由は LastError）。
    /// </summary>
    public bool EnsureLoaded(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        if (_disposed)
        {
            _error = "このエフェクトはすでに閉じています。";
            return false;
        }

        IVst3PluginInstance? current = _instance;
        if (current is not null && current.SampleRate == sampleRate && !_faulted)
        {
            return true;
        }

        byte[]? state = SaveState();
        IVst3PluginInstance created;
        try
        {
            created = _host.Load(PluginPath, ClassId, sampleRate, MaxBlockFrames);
        }
        catch (Exception ex)
        {
            // どんな理由でも（ファイルがない、壊れている、楽器である等）チェーンは止めずに知らせる
            _error = $"読み込めませんでした: {ex.Message}";
            return false;
        }

        string? error = null;
        if (state is not null)
        {
            try
            {
                created.LoadState(state);
            }
            catch (Exception ex)
            {
                // 設定が戻せなくてもプラグインは使えるので、知らせたうえで初期設定のまま使う
                error = $"保存した設定を戻せませんでした: {ex.Message}";
            }
        }

        ClassId = created.ClassId;
        lock (_gate)
        {
            _instance = created;
            _faulted = false;
        }

        // 音声スレッドは _gate の中でだけプラグインを使うので、入れ替えたあとは古いものを安全に閉じられる
        current?.Dispose();
        _error = error;
        return true;
    }

    /// <summary>プラグインの今の設定を取り出す（UI スレッド）。取り出せなければ最後に取り出せた設定。</summary>
    public byte[]? SaveState()
    {
        IVst3PluginInstance? instance = _instance;
        if (instance is not null)
        {
            try
            {
                _state = instance.SaveState();
            }
            catch (Exception ex)
            {
                // 取り出せないときは前の設定を使う（保存のたびにエラーにはしない）
                _error = $"設定を取り出せませんでした: {ex.Message}";
            }
        }

        return _state;
    }

    /// <summary>VST3 には一般的な「状態を消す」操作がないので何もしない。</summary>
    public override void Reset()
    {
    }

    /// <summary>プラグインを閉じる。設定は残すので、閉じたあとも SaveState で取り出せる。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        SaveState();
        IVst3PluginInstance? instance;
        lock (_gate)
        {
            instance = _instance;
            _instance = null;
            _disposed = true;
        }

        instance?.Dispose();
    }

    /// <summary>
    /// チャンネル数を合わせて写す。写し先が1チャンネルで写し元が複数なら平均、
    /// それ以外は写し先のチャンネルごとに同じ番号（足りなければ最後）のチャンネルを使う。
    /// </summary>
    internal static void MapChannels(ReadOnlySpan<float> source, int sourceChannels, Span<float> destination, int destinationChannels, int frames)
    {
        for (int f = 0; f < frames; f++)
        {
            int s = f * sourceChannels;
            int d = f * destinationChannels;
            if (destinationChannels == 1 && sourceChannels > 1)
            {
                float sum = 0;
                for (int c = 0; c < sourceChannels; c++)
                {
                    sum += source[s + c];
                }

                destination[d] = sum / sourceChannels;
                continue;
            }

            for (int c = 0; c < destinationChannels; c++)
            {
                destination[d + c] = source[s + Math.Min(c, sourceChannels - 1)];
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPrepare()
    {
        // バッファは最大の大きさで最初に確保してあるので、ここでは何もしない
    }

    /// <inheritdoc />
    protected override void ProcessCore(Span<float> samples)
    {
        lock (_gate)
        {
            IVst3PluginInstance? instance = _instance;
            if (instance is null || _faulted || instance.SampleRate != SampleRate)
            {
                return;
            }

            int inputChannels = instance.InputChannels;
            int outputChannels = instance.OutputChannels;
            if (inputChannels is < 1 or > MaxPluginChannels || outputChannels is < 1 or > MaxPluginChannels)
            {
                Fault($"対応していないチャンネル数です（入力 {inputChannels}、出力 {outputChannels}）。");
                return;
            }

            int channels = Channels;
            int frames = samples.Length / channels;
            int block = Math.Min(MaxBlockFrames, instance.MaxBlockFrames);
            if (block < 1)
            {
                Fault("プラグインが処理できるフレーム数が 0 です。");
                return;
            }

            try
            {
                for (int start = 0; start < frames; start += block)
                {
                    int n = Math.Min(block, frames - start);
                    Span<float> part = samples.Slice(start * channels, n * channels);
                    MapChannels(part, channels, _input, inputChannels, n);
                    instance.Process(_input.AsSpan(0, n * inputChannels), _output.AsSpan(0, n * outputChannels), n);
                    MapChannels(_output, outputChannels, part, channels, n);
                }
            }
            catch (Exception ex)
            {
                // 音声スレッドで例外を投げると音全体が止まるため、このプラグインだけ素通しにする
                Fault($"処理中にエラーが起きたため止めました: {ex.Message}");
            }
        }
    }

    private static string DisplayNameOf(string pluginPath, string? displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        return string.IsNullOrWhiteSpace(displayName) ? Path.GetFileNameWithoutExtension(pluginPath) : displayName;
    }

    private void Fault(string message)
    {
        _faulted = true;
        _error = message;
    }
}
