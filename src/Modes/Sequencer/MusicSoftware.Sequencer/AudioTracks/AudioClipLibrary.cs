using MusicSoftware.Audio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>音声ファイルを読んでステレオの float にする（読めないときは例外を投げる）。</summary>
public interface IAudioClipDecoder
{
    /// <summary>ファイル選択ダイアログのフィルター</summary>
    string DialogFilter { get; }

    /// <summary>ファイルを読む（チャンネル数・周波数はファイルのまま）。</summary>
    ISampleProvider Open(string path, out IDisposable owner);
}

/// <summary>WAV だけを読む（どの OS でも動く）。画面側は MP3 なども読めるものに差し替える。</summary>
public sealed class WavAudioClipDecoder : IAudioClipDecoder
{
    /// <inheritdoc />
    public string DialogFilter => "WAV ファイル (*.wav)|*.wav";

    /// <inheritdoc />
    public ISampleProvider Open(string path, out IDisposable owner)
    {
        var reader = new WaveFileReader(path);
        owner = reader;
        return reader.ToSampleProvider();
    }
}

/// <summary>
/// 音声クリップのファイルを読み込み、指定の周波数・ステレオにして覚えておく（同じファイルは1回だけ読む）。
/// ファイルが更新されていたら読み直す。読めないファイルは null を返し、理由を <see cref="LastError"/> に残す。
/// UI スレッドと書き出しのスレッドから呼ばれるため、ロックで守る。
/// </summary>
public sealed class AudioClipLibrary
{
    /// <summary>1ファイルの長さの上限（秒）。これより長い分は読まない</summary>
    public const double MaxSeconds = 20 * 60;

    private readonly object _lock = new();
    private readonly Dictionary<string, (DateTime Stamp, AudioClipData Data)> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>作成する。</summary>
    /// <param name="decoder">ファイルを読む部品（null なら WAV だけ）</param>
    /// <param name="sampleRate">変換後のサンプリング周波数</param>
    public AudioClipLibrary(IAudioClipDecoder? decoder = null, int sampleRate = 48000)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        Decoder = decoder ?? new WavAudioClipDecoder();
        SampleRate = sampleRate;
    }

    /// <summary>ファイルを読む部品</summary>
    public IAudioClipDecoder Decoder { get; }

    /// <summary>変換後のサンプリング周波数</summary>
    public int SampleRate { get; }

    /// <summary>最後に読めなかった理由（読めたら null）</summary>
    public string? LastError { get; private set; }

    /// <summary>覚えているファイルの数</summary>
    public int CachedCount
    {
        get
        {
            lock (_lock)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>ファイルを読む（覚えていればそれを返す）。読めなければ null。</summary>
    public AudioClipData? Get(string? path)
    {
        lock (_lock)
        {
            LastError = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                LastError = "ファイルが指定されていません。";
                return null;
            }

            if (!File.Exists(path))
            {
                LastError = $"ファイルが見つかりません：{Path.GetFileName(path)}";
                return null;
            }

            DateTime stamp = File.GetLastWriteTimeUtc(path);
            if (_cache.TryGetValue(path, out var hit) && hit.Stamp == stamp)
            {
                return hit.Data;
            }

            try
            {
                AudioClipData data = Decode(path);
                _cache[path] = (stamp, data);
                return data;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                LastError = FailureExplainer.Short($"音声ファイルを読めません：{Path.GetFileName(path)}", ex);
                return null;
            }
        }
    }

    /// <summary>覚えているデータを捨てる。</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _cache.Clear();
        }
    }

    private AudioClipData Decode(string path)
    {
        ISampleProvider source = Decoder.Open(path, out IDisposable owner);
        using (owner)
        {
            return ReadAll(source, SampleRate);
        }
    }

    /// <summary>最後まで（上限まで）読み、ステレオ・指定の周波数にする。</summary>
    internal static AudioClipData ReadAll(ISampleProvider source, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(source);
        int channels = source.WaveFormat.Channels;
        if (channels < 1 || channels > 2)
        {
            throw new NotSupportedException($"{channels} チャンネルの音声には対応していません（モノラルかステレオ）。");
        }

        ISampleProvider stereo = channels == 1 ? new MonoToStereoSampleProvider(source) : source;
        if (stereo.WaveFormat.SampleRate != sampleRate)
        {
            // 高音が削れないよう高音質の変換を使う（Issue #129）
            stereo = new HighQualityResampler(stereo, sampleRate);
        }

        long limit = (long)(MaxSeconds * sampleRate) * 2;
        var samples = new List<float>();
        var chunk = new float[sampleRate / 10 * 2];
        while (samples.Count < limit)
        {
            int read = stereo.Read(chunk.AsSpan());
            if (read <= 0)
            {
                break;
            }

            samples.AddRange(chunk.AsSpan(0, (int)Math.Min(read, limit - samples.Count)));
        }

        if (samples.Count % 2 != 0)
        {
            samples.RemoveAt(samples.Count - 1);
        }

        return new AudioClipData(samples.ToArray(), sampleRate);
    }
}
