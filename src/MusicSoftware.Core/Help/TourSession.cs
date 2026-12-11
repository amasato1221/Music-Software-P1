namespace MusicSoftware.Core.Help;

/// <summary>
/// 機能ツアーの進み具合（今どの場所を案内しているか）。画面は <see cref="Current"/> を見てモードを切り替え、部品を囲む。
/// </summary>
public sealed class TourSession
{
    private readonly IReadOnlyList<TourStep> _steps;

    /// <summary>最初の場所から始める。</summary>
    /// <exception cref="ArgumentException">場所が1つもない</exception>
    public TourSession(IReadOnlyList<TourStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0)
        {
            throw new ArgumentException("案内する場所が1つもありません。", nameof(steps));
        }

        _steps = steps;
    }

    /// <summary>今の場所の番号（0 から）</summary>
    public int Index { get; private set; }

    /// <summary>場所の数</summary>
    public int Count => _steps.Count;

    /// <summary>今の場所</summary>
    public TourStep Current => _steps[Index];

    /// <summary>終わったか（最後の場所で「次へ」を押した、またはスキップした）</summary>
    public bool IsFinished { get; private set; }

    /// <summary>「戻る」を押せるか（最初の場所でなく、終わっていない）</summary>
    public bool CanGoBack => Index > 0 && !IsFinished;

    /// <summary>最後の場所か（「次へ」の代わりに「終わる」と出す）</summary>
    public bool IsLast => Index == _steps.Count - 1;

    /// <summary>進み具合の表示（例 "3 / 17"）</summary>
    public string ProgressText => $"{Index + 1} / {_steps.Count}";

    /// <summary>次へ進む。最後の場所なら終わる。終わっていれば何もしない。</summary>
    /// <returns>次の場所へ進んだら true（終わった・終わっていたら false）</returns>
    public bool MoveNext()
    {
        if (IsFinished)
        {
            return false;
        }

        if (IsLast)
        {
            IsFinished = true;
            return false;
        }

        Index++;
        return true;
    }

    /// <summary>前の場所へ戻る。戻れなければ何もしない。</summary>
    /// <returns>戻ったら true</returns>
    public bool MoveBack()
    {
        if (!CanGoBack)
        {
            return false;
        }

        Index--;
        return true;
    }

    /// <summary>途中で終わる。</summary>
    public void Skip() => IsFinished = true;
}
