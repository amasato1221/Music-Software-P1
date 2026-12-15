namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// MIDI のペダル・ピッチベンド・モジュレーションの動きを、オートメーションの点の並びにする決まり（録音と MIDI ファイルの読み込みで共用、Issue #165）。
/// 点の並びは位置の順に足していく前提（同じ位置に 2 点あれば段差）。
/// </summary>
public static class ControllerPoints
{
    /// <summary>段差の点（ペダル）を足す。前と同じ値なら置かない。初めの点の前は rest（離している）。</summary>
    public static void AddStep(List<AutomationPoint> points, long tick, double value, double rest)
    {
        double before = points.Count > 0 ? points[^1].Value : rest;
        if (before == value)
        {
            // 変わっていない。初めが「離す」なら、離している印だけ置く
            if (points.Count == 0)
            {
                points.Add(new AutomationPoint(tick, value));
            }

            return;
        }

        points.Add(new AutomationPoint(tick, before));
        points.Add(new AutomationPoint(tick, value));
    }

    /// <summary>続けて変わる値（ピッチベンド・モジュレーション）の点を足す。初めの点の前は rest にして段差で始める。同じ位置の点は置き換える。</summary>
    public static void AddPoint(List<AutomationPoint> points, long tick, double value, double rest)
    {
        if (points.Count == 0)
        {
            if (value != rest)
            {
                points.Add(new AutomationPoint(tick, rest));
            }

            points.Add(new AutomationPoint(tick, value));
            return;
        }

        // 同じ位置の点は新しい値に置き換える（初めの段差の 2 点目も同じ）
        if (points[^1].Tick == tick)
        {
            points[^1] = new AutomationPoint(tick, value);
            return;
        }

        points.Add(new AutomationPoint(tick, value));
    }
}
