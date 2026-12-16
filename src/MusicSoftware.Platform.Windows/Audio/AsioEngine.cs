using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.Logging;
using NAudio.Wave;

namespace MusicSoftware.Platform.Windows.Audio;

/// <summary>
/// ASIO ドライバーを入出力の両方（デュプレックス）で開き、出力（共通ミキサー）と録音の入力で共有する。
/// ASIO は入力と出力を同じ装置で扱う決まりなので、出力が ASIO のあいだは録音もここから受け取る。
/// </summary>
internal sealed class AsioEngine
{
    /// <summary>ミキサーと同じサンプリング周波数（これに対応しないドライバーは使わない）</summary>
    public const int SampleRate = 48000;

    /// <summary>入力として開くチャンネルの上限</summary>
    private const int MaxInputChannels = 16;

    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private AsioDevice? _device;
    private ISampleProvider? _source;
    private float[] _mix = Array.Empty<float>();
    private float[] _input = Array.Empty<float>();
    private IAsioInputSink? _sink;
    private int _sinkFirst;
    private int _sinkCount;

    /// <summary>作成する（ドライバーはまだ開かない）。</summary>
    public AsioEngine(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>ドライバーが止まった・外れたとき（例外は null のこともある）</summary>
    public event EventHandler<Exception?>? Stopped;

    /// <summary>開いているか</summary>
    public bool IsOpen
    {
        get
        {
            lock (_lock)
            {
                return _device is not null;
            }
        }
    }

    /// <summary>開いているドライバー名</summary>
    public string? DriverName { get; private set; }

    /// <summary>入力チャンネルの名前（開いていなければ空）</summary>
    public IReadOnlyList<string> InputChannelNames { get; private set; } = Array.Empty<string>();

    /// <summary>出力の遅れ（ミリ秒、ドライバーの報告値）</summary>
    public double OutputLatencyMs { get; private set; }

    /// <summary>入力の遅れ（ミリ秒、ドライバーの報告値）</summary>
    public double InputLatencyMs { get; private set; }

    /// <summary>入っている ASIO ドライバーの名前</summary>
    public static IReadOnlyList<string> GetDriverNames()
    {
        try
        {
            return AsioDevice.GetDriverNames();
        }
        catch (Exception)
        {
            // ASIO のレジストリが読めないなど。ASIO を選べないだけにする
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// ドライバーを開いて鳴らし始める。開けない・48kHz に対応しないときは例外。
    /// </summary>
    /// <param name="driverName">ドライバー名（null は最初のドライバー）</param>
    /// <param name="source">鳴らす音（48kHz・ステレオ・float）</param>
    public void Open(string? driverName, ISampleProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_lock)
        {
            CloseInternal();
            IReadOnlyList<string> drivers = GetDriverNames();
            string name = driverName is not null && drivers.Contains(driverName)
                ? driverName
                : drivers.FirstOrDefault() ?? throw new InvalidOperationException("ASIO ドライバーが見つかりません。");
            AsioDevice device = AsioDevice.Open(name);
            try
            {
                if (!device.IsSampleRateSupported(SampleRate))
                {
                    throw new NotSupportedException($"ASIO ドライバー（{name}）が {SampleRate}Hz に対応していません。");
                }

                var caps = device.Capabilities;
                int inputs = Math.Min(caps.NbInputChannels, MaxInputChannels);
                if (caps.NbOutputChannels < 1)
                {
                    throw new NotSupportedException($"ASIO ドライバー（{name}）に出力がありません。");
                }

                int[] outputs = caps.NbOutputChannels >= 2 ? new[] { 0, 1 } : new[] { 0 };
                _source = source;
                device.InitDuplex(new AsioDuplexOptions
                {
                    InputChannels = Enumerable.Range(0, inputs).ToArray(),
                    OutputChannels = outputs,
                    SampleRate = SampleRate,
                    Processor = Process,
                });
                device.Stopped += OnDeviceStopped;
                device.Start();
                InputChannelNames = Enumerable.Range(0, inputs).Select(i => caps.InputChannelInfos[i].name ?? string.Empty).ToList();
                OutputLatencyMs = AsioRouting.FramesToMs(device.OutputLatencySamples, SampleRate);
                InputLatencyMs = AsioRouting.FramesToMs(device.InputLatencySamples, SampleRate);
                DriverName = name;
                _device = device;
                _logger.Info($"ASIO を開きました: {name}（入力 {inputs}ch、出力の遅れ {OutputLatencyMs:0.0}ms、入力の遅れ {InputLatencyMs:0.0}ms）");
            }
            catch
            {
                device.Dispose();
                _source = null;
                throw;
            }
        }
    }

    /// <summary>閉じる（入力を受けていた先には Stopped で知らせる）。</summary>
    public void Close()
    {
        bool wasOpen;
        lock (_lock)
        {
            wasOpen = _device is not null;
            CloseInternal();
        }

        if (wasOpen)
        {
            Stopped?.Invoke(this, null);
        }
    }

    /// <summary>ドライバーの設定画面を開く。</summary>
    public void ShowControlPanel(string driverName)
    {
        lock (_lock)
        {
            if (_device is not null && _device.DriverName == driverName)
            {
                _device.ShowControlPanel();
                return;
            }
        }

        using AsioDevice device = AsioDevice.Open(driverName);
        device.ShowControlPanel();
    }

    /// <summary>録音の入力を受け取る先をつなぐ（first から count チャンネル）。</summary>
    public void Attach(IAsioInputSink sink, int first, int count)
    {
        lock (_lock)
        {
            _sinkFirst = first;
            _sinkCount = count;
            _sink = sink;
        }
    }

    /// <summary>録音の入力を受け取る先を外す。</summary>
    public void Detach(IAsioInputSink sink)
    {
        lock (_lock)
        {
            if (ReferenceEquals(_sink, sink))
            {
                _sink = null;
            }
        }
    }

    private void CloseInternal()
    {
        _sink = null;
        if (_device is null)
        {
            return;
        }

        AsioDevice device = _device;
        _device = null;
        device.Stopped -= OnDeviceStopped;
        try
        {
            device.Stop();
        }
        catch (Exception ex)
        {
            _logger.Warn("ASIO を止められませんでした", ex);
        }

        device.Dispose();
        _source = null;
        DriverName = null;
        InputChannelNames = Array.Empty<string>();
        OutputLatencyMs = 0;
        InputLatencyMs = 0;
    }

    /// <summary>ASIO のスレッドで 1 バッファごとに呼ばれる。ミキサーの音を出し、入力を録音へ渡す。</summary>
    private void Process(in AsioProcessBuffers buffers)
    {
        int frames = buffers.Frames;
        ISampleProvider? source = _source;
        if (source is not null)
        {
            if (_mix.Length < frames * 2)
            {
                _mix = new float[frames * 2];
            }

            Span<float> mix = _mix.AsSpan(0, frames * 2);
            int read = source.Read(mix);
            mix[read..].Clear();
            if (buffers.OutputChannelCount >= 2)
            {
                AsioRouting.Deinterleave(mix, buffers.GetOutput(0), buffers.GetOutput(1));
            }
            else
            {
                // 出力が 1 チャンネルしかない装置では左だけ鳴らす
                Span<float> mono = buffers.GetOutput(0);
                for (int i = 0; i < frames; i++)
                {
                    mono[i] = mix[i * 2];
                }
            }
        }

        IAsioInputSink? sink = _sink;
        int first = _sinkFirst;
        int count = _sinkCount;
        if (sink is null || first + count > buffers.InputChannelCount)
        {
            return;
        }

        if (_input.Length < frames * count)
        {
            _input = new float[frames * count];
        }

        ReadOnlySpan<float> second = count == 2 ? buffers.GetInput(first + 1) : ReadOnlySpan<float>.Empty;
        int written = AsioRouting.Interleave(buffers.GetInput(first), second, _input);
        sink.OnInput(_input, written);
    }

    private void OnDeviceStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null)
        {
            return;
        }

        _logger.Warn("ASIO が止まりました", e.Exception);
        lock (_lock)
        {
            CloseInternal();
        }

        Stopped?.Invoke(this, e.Exception);
    }
}

/// <summary>ASIO の入力を受け取る先（ASIO のスレッドから呼ばれる）。</summary>
internal interface IAsioInputSink
{
    /// <summary>入力（float、チャンネルはインターリーブ）。配列は使い回される。</summary>
    void OnInput(float[] samples, int count);
}
