using MusicSoftware.Audio.Dsp;

namespace MusicSoftware.Recorder.Recording;

/// <summary>
/// 入力のピークをためて、一定間隔（既定 30回/秒）で左右のレベルを知らせる（音声スレッドで new しない）。
/// </summary>
public sealed class LevelAccumulator
{
    private readonly int _updatesPerSecond;
    private float _left;
    private float _right;
    private int _frames;

    /// <summary>作成する。</summary>
    public LevelAccumulator(int updatesPerSecond = 30)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(updatesPerSecond, 0);
        _updatesPerSecond = updatesPerSecond;
    }

    /// <summary>直前に知らせた分の長さ（秒）。ピーク保持・入力の判定の時間に使う。</summary>
    public double LastSeconds { get; private set; }

    /// <summary>
    /// サンプルを加える。知らせる時期になったら true を返し、left/right にピーク（dB）を入れてためた分を消す。
    /// モノラルの場合は左右とも同じ値。
    /// </summary>
    public bool Add(ReadOnlySpan<float> samples, int channels, int sampleRate, out float leftDb, out float rightDb)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(channels, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);
        int frames = samples.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            float l = Math.Abs(samples[f * channels]);
            float r = channels > 1 ? Math.Abs(samples[f * channels + 1]) : l;
            _left = Math.Max(_left, l);
            _right = Math.Max(_right, r);
        }

        _frames += frames;
        if (_frames < sampleRate / _updatesPerSecond)
        {
            leftDb = rightDb = LevelMeter.FloorDb;
            return false;
        }

        LastSeconds = (double)_frames / sampleRate;
        leftDb = LevelMeter.ToDb(_left);
        rightDb = LevelMeter.ToDb(_right);
        _left = _right = 0;
        _frames = 0;
        return true;
    }
}
