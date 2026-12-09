namespace MusicSoftware.Sequencer.Export;

/// <summary>試聴にかけるマスタリングの設定（解析から決めた調整内容と音量合わせ）。</summary>
/// <param name="Plan">調整内容</param>
/// <param name="MakeupGainDb">音量の増減（dB）</param>
public sealed record MasteringSettings(MasteringPlan Plan, double MakeupGainDb);

/// <summary>
/// マスタリング補助の処理の並び（低域・高域シェルフ → コンプ → 音量合わせ → リミッター）。
/// 書き出しと再生中の試聴の両方で使い、同じ設定なら同じ音になるようにする。
/// 状態を持つので、1 つの音の流れにつき 1 つ作る（別のスレッドから同時に処理しない）。
/// </summary>
public sealed class MasteringChain
{
    private readonly Biquad[] _low;
    private readonly Biquad[] _high;
    private readonly Compressor _compressor;
    private readonly Limiter _limiter;
    private double _makeupGainDb;
    private float _gain = 1;

    /// <summary>作成する。</summary>
    /// <param name="sampleRate">サンプリング周波数</param>
    /// <param name="plan">調整内容</param>
    /// <param name="makeupGainDb">音量の増減（dB）。書き出しでは EQ・コンプの後に測ってから設定する</param>
    public MasteringChain(int sampleRate, MasteringPlan plan, double makeupGainDb = 0)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Plan = plan;
        _low = new[] { Biquad.LowShelf(sampleRate, MasteringPlanner.LowShelfHz, plan.LowShelfDb), Biquad.LowShelf(sampleRate, MasteringPlanner.LowShelfHz, plan.LowShelfDb) };
        _high = new[] { Biquad.HighShelf(sampleRate, MasteringPlanner.HighShelfHz, plan.HighShelfDb), Biquad.HighShelf(sampleRate, MasteringPlanner.HighShelfHz, plan.HighShelfDb) };
        _compressor = new Compressor(sampleRate, plan.CompThresholdDb, plan.CompRatio);
        _limiter = new Limiter(sampleRate, plan.CeilingDb);
        MakeupGainDb = makeupGainDb;
    }

    /// <summary>設定から作る（試聴用）。</summary>
    public static MasteringChain From(int sampleRate, MasteringSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new MasteringChain(sampleRate, settings.Plan, settings.MakeupGainDb);
    }

    /// <summary>調整内容</summary>
    public MasteringPlan Plan { get; }

    /// <summary>音量の増減（dB）</summary>
    public double MakeupGainDb
    {
        get => _makeupGainDb;
        set
        {
            _makeupGainDb = value;
            _gain = (float)Math.Pow(10, value / 20);
        }
    }

    /// <summary>リミッターの先読みで遅れるフレーム数</summary>
    public int Latency => _limiter.Latency;

    /// <summary>コンプの最大圧縮量（dB）</summary>
    public double CompReductionDb => _compressor.MaxReductionDb;

    /// <summary>リミッターの最大の下げ幅（dB）</summary>
    public double LimiterReductionDb => _limiter.MaxReductionDb;

    /// <summary>前半：EQ とコンプをその場でかける（ステレオ交互）。</summary>
    public void Shape(Span<float> block)
    {
        for (int i = 0; i + 1 < block.Length; i += 2)
        {
            block[i] = (float)_high[0].Process(_low[0].Process(block[i]));
            block[i + 1] = (float)_high[1].Process(_low[1].Process(block[i + 1]));
        }

        _compressor.Process(block);
    }

    /// <summary>後半：音量を合わせてリミッターをかける（出力は <see cref="Latency"/> フレーム遅れる）。</summary>
    public void Finish(Span<float> block)
    {
        for (int i = 0; i < block.Length; i++)
        {
            block[i] *= _gain;
        }

        _limiter.Process(block);
    }

    /// <summary>全部をその場でかける（再生中の試聴用）。</summary>
    public void Process(Span<float> block)
    {
        Shape(block);
        Finish(block);
    }

    /// <summary>リミッターに残っている分を出す（書き出しの最後に使う）。</summary>
    public float[] Flush() => _limiter.Flush();
}
