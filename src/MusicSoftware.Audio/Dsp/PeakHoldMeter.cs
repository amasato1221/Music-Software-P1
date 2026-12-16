namespace MusicSoftware.Audio.Dsp;

/// <summary>
/// メーター 1 本分のピーク保持と音割れの印（docs/02_詳細設計書.md 7.8）。
/// 一定間隔で届くピーク（dB）を受け取り、いちばん大きかった値を <see cref="HoldSeconds"/> 秒残してから、
/// 1 秒あたり <see cref="FallDbPerSecond"/> dB ずつ下げる。<see cref="ClipDb"/> 以上が届いたら音割れの印を点け、
/// <see cref="ClearClip"/> を呼ぶまで消さない。時間は呼び出し側が渡す（音声のサンプル数から求めるので、テストでも同じに動く）。
/// </summary>
public sealed class PeakHoldMeter
{
    /// <summary>ピークを残す秒数</summary>
    public const double HoldSeconds = 2.0;

    /// <summary>保持が終わったあとに下がる速さ（dB/秒）</summary>
    public const double FallDbPerSecond = 20.0;

    /// <summary>
    /// 音割れとみなす大きさ（dB）。振幅 0.99885 以上。16 ビットの最大値（-0.0003 dB）や、1 を超えた浮動小数の値を拾う。
    /// </summary>
    public const float ClipDb = -0.01f;

    private double _holdLeft;

    /// <summary>保持しているピーク（dB、下限は <see cref="LevelMeter.FloorDb"/>）</summary>
    public float PeakDb { get; private set; } = LevelMeter.FloorDb;

    /// <summary>メーター表示用のピークの割合（0～1）</summary>
    public float PeakRatio => LevelMeter.ToRatio(PeakDb);

    /// <summary>音割れの印が点いているか</summary>
    public bool IsClipped { get; private set; }

    /// <summary>
    /// 新しいピークを加える。
    /// </summary>
    /// <param name="levelDb">前回からのピーク（dB）。NaN は下限として扱う</param>
    /// <param name="seconds">前回からの秒数（0 未満は 0）</param>
    /// <returns>この呼び出しで音割れの印が新しく点いたら true（点いたままのときは false）</returns>
    public bool Update(float levelDb, double seconds)
    {
        float level = float.IsNaN(levelDb) ? LevelMeter.FloorDb : levelDb;
        double dt = Math.Max(0, seconds);
        if (level >= PeakDb)
        {
            PeakDb = level;
            _holdLeft = HoldSeconds;
        }
        else
        {
            double fallSeconds = Math.Max(0, dt - _holdLeft);
            _holdLeft = Math.Max(0, _holdLeft - dt);
            float fallen = (float)(PeakDb - fallSeconds * FallDbPerSecond);
            PeakDb = Math.Max(Math.Max(fallen, level), LevelMeter.FloorDb);
        }

        if (level >= ClipDb && !IsClipped)
        {
            IsClipped = true;
            return true;
        }

        return false;
    }

    /// <summary>音割れの印を消す（利用者が押したとき）。</summary>
    public void ClearClip() => IsClipped = false;

    /// <summary>ピークを下限に戻す（入力を止めたときなど）。音割れの印は残す（押すまで消さないため）。</summary>
    public void ResetPeak()
    {
        PeakDb = LevelMeter.FloorDb;
        _holdLeft = 0;
    }
}
