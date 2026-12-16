using MusicSoftware.Audio.Effects;

namespace MusicSoftware.Synth.Engine;

/// <summary>
/// シンセの音色に付くエフェクト（コーラス → ディレイ → リバーブ）。
/// 録音・ミキサーと同じ MusicSoftware.Audio.Effects の部品を使う。音声スレッドだけが触る。
/// </summary>
internal sealed class SynthEffects
{
    private readonly ChorusEffect _chorus = new();
    private readonly DelayEffect _delay = new();
    private readonly ReverbEffect _reverb = new();

    /// <summary>作成する（すべて使わない状態）。</summary>
    /// <param name="sampleRate">サンプリング周波数（左右2チャンネルで用意する）</param>
    public SynthEffects(int sampleRate)
    {
        foreach (IEffect effect in All)
        {
            effect.Prepare(sampleRate, 2);
            effect.Enabled = false;
        }
    }

    /// <summary>コーラス（確認用）</summary>
    internal ChorusEffect Chorus => _chorus;

    /// <summary>ディレイ（確認用）</summary>
    internal DelayEffect Delay => _delay;

    /// <summary>リバーブ（確認用）</summary>
    internal ReverbEffect Reverb => _reverb;

    /// <summary>かける順のエフェクト</summary>
    private IEffect[] All => new IEffect[] { _chorus, _delay, _reverb };

    /// <summary>
    /// 音色の設定を写す。使わない状態から使う状態に変わったものは、前の残りが鳴らないよう内部を消してから使う。
    /// </summary>
    public void Apply(SynthPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        Set(_chorus, patch.ChorusEnabled, patch.ChorusRate, patch.ChorusDepth, patch.ChorusMix);
        Set(_delay, patch.DelayEnabled, patch.DelayTime, patch.DelayFeedback, patch.DelayMix);
        Set(_reverb, patch.ReverbEnabled, patch.ReverbSize, patch.ReverbDecay, patch.ReverbMix);
    }

    /// <summary>左右交互に並んだサンプル列にその場でかける。</summary>
    public void Process(Span<float> stereo)
    {
        _chorus.Process(stereo);
        _delay.Process(stereo);
        _reverb.Process(stereo);
    }

    /// <summary>残響などの内部状態を消す。</summary>
    public void Reset()
    {
        foreach (IEffect effect in All)
        {
            effect.Reset();
        }
    }

    /// <summary>1つのエフェクトにオン／オフと3つのつまみの値を写す（パラメーターの並びはエフェクト側の順）。</summary>
    private static void Set(IEffect effect, bool enabled, double first, double second, double third)
    {
        if (enabled && !effect.Enabled)
        {
            effect.Reset();
        }

        effect.Enabled = enabled;
        effect.Parameters[0].Value = (float)first;
        effect.Parameters[1].Value = (float)second;
        effect.Parameters[2].Value = (float)third;
    }
}
