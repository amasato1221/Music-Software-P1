namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// オートメーションの点1つ。値はパラメーターによらず 0～1 の正規化値で持つ。
/// 点の編集は「点の並びを丸ごと入れ替える」形で行うため、値型にしている。
/// </summary>
/// <param name="Tick">位置（ティック、0以上）</param>
/// <param name="Value">値（0～1）</param>
public readonly record struct AutomationPoint(long Tick, double Value);

/// <summary>
/// オートメーションのレーン1本（トラックの1つのパラメーターを時間に沿って変える線）。
/// 点は位置の順に並べる。同じ位置に2点あるときは、その位置で値が段差になる（後の点の値になる）。
/// </summary>
public sealed class AutomationLane
{
    /// <summary>JSON 読み込み用。</summary>
    public AutomationLane()
    {
    }

    /// <summary>パラメーターを指定して作る。</summary>
    /// <param name="parameterId">パラメーターの ID（"track.volume" など）</param>
    public AutomationLane(string parameterId)
    {
        ParameterId = parameterId ?? throw new ArgumentNullException(nameof(parameterId));
    }

    /// <summary>パラメーターの ID（<see cref="AutomationParameters"/> を参照）</summary>
    public string ParameterId { get; set; } = string.Empty;

    /// <summary>画面に表示するか（表示しなくても再生には使う）</summary>
    public bool IsVisible { get; set; } = true;

    /// <summary>位置の順に並んだ点</summary>
    public List<AutomationPoint> Points { get; set; } = new();
}
