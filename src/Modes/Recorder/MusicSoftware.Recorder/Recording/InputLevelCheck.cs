namespace MusicSoftware.Recorder.Recording;

/// <summary>録音前の入力の大きさの判定。</summary>
public enum InputLevelVerdict
{
    /// <summary>まだ判定に足りる時間を見ていない</summary>
    Checking,

    /// <summary>小さすぎる</summary>
    TooQuiet,

    /// <summary>ちょうどよい</summary>
    Good,

    /// <summary>大きすぎる</summary>
    TooLoud,
}

/// <summary>
/// 録音が始まる前の入力を直近 <see cref="WindowSeconds"/> 秒見て、大きさがちょうどよいかを判定する（docs/02_詳細設計書.md 7.8）。
/// 直近の範囲でいちばん大きかったピークが <see cref="LoudDb"/> 以上なら大きすぎ、<see cref="QuietDb"/> 未満なら小さすぎ、それ以外はちょうどよい。
/// </summary>
public sealed class InputLevelCheck
{
    /// <summary>判定に使う秒数</summary>
    public const double WindowSeconds = 3.0;

    /// <summary>これ以上のピークがあれば大きすぎ（dB）</summary>
    public const float LoudDb = -3f;

    /// <summary>ピークの最大がこれ未満なら小さすぎ（dB）</summary>
    public const float QuietDb = -24f;

    private readonly Queue<(double Seconds, float PeakDb)> _blocks = new();
    private double _totalSeconds;

    /// <summary>今の判定</summary>
    public InputLevelVerdict Verdict { get; private set; } = InputLevelVerdict.Checking;

    /// <summary>
    /// 一定間隔のピーク（左右の大きい方、dB）を加えて判定し直す。
    /// </summary>
    /// <param name="peakDb">前回からのピーク（dB）。NaN は無音として扱う</param>
    /// <param name="seconds">前回からの秒数（0 以下は加えない）</param>
    /// <returns>判定が変わったら true</returns>
    public bool Add(float peakDb, double seconds)
    {
        if (seconds <= 0)
        {
            return false;
        }

        _blocks.Enqueue((seconds, float.IsNaN(peakDb) ? float.NegativeInfinity : peakDb));
        _totalSeconds += seconds;

        // 一番古い分を除いても判定の秒数が足りるなら除く
        while (_blocks.Count > 1 && _totalSeconds - _blocks.Peek().Seconds >= WindowSeconds)
        {
            _totalSeconds -= _blocks.Dequeue().Seconds;
        }

        InputLevelVerdict verdict = Judge();
        if (verdict == Verdict)
        {
            return false;
        }

        Verdict = verdict;
        return true;
    }

    /// <summary>見た分を消して「確認中」に戻す（録音を始めたとき・入力を止めたとき）。</summary>
    public void Reset()
    {
        _blocks.Clear();
        _totalSeconds = 0;
        Verdict = InputLevelVerdict.Checking;
    }

    /// <summary>判定の表示（「確認中」は空文字ではなく「確認中…」）。</summary>
    public static string TextOf(InputLevelVerdict verdict) => verdict switch
    {
        InputLevelVerdict.TooQuiet => "入力: 小さすぎます（マイクを近づけるか、入力の音量を上げてください）",
        InputLevelVerdict.Good => "入力: ちょうどよい大きさです",
        InputLevelVerdict.TooLoud => "入力: 大きすぎます（マイクやオーディオインターフェースの音量を下げてください）",
        _ => "入力: 大きさを確認中…",
    };

    private InputLevelVerdict Judge()
    {
        if (_totalSeconds < WindowSeconds)
        {
            return InputLevelVerdict.Checking;
        }

        float max = float.NegativeInfinity;
        foreach ((double _, float peak) in _blocks)
        {
            max = Math.Max(max, peak);
        }

        if (max >= LoudDb)
        {
            return InputLevelVerdict.TooLoud;
        }

        return max < QuietDb ? InputLevelVerdict.TooQuiet : InputLevelVerdict.Good;
    }
}
