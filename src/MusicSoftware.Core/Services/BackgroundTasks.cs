namespace MusicSoftware.Core.Services;

/// <summary>
/// 時間のかかる処理（書き出し・エフェクト適用・変換・URL 取り込み・パート分離・AI モデルの取得）の進み具合を
/// ステータスバーとタスクバー（Mac は Dock）にまとめて出す窓口（Issue #181、詳細設計書 2.31）。
/// 画面のスレッドから呼ぶ（進み具合はモードが画面のスレッドへ渡してから知らせる）。
/// </summary>
public interface IBackgroundTasks
{
    /// <summary>
    /// 処理を始めたことを知らせる。終わったら <see cref="IBackgroundTask.Complete"/>、中止・失敗なら Dispose だけ呼ぶ。
    /// 終わったときの文は今までどおり <see cref="IStatusReporter"/> で出す（お知らせの履歴に残る）。
    /// </summary>
    /// <param name="name">処理の名前（ステータスバーに出す。例「書き出し」）</param>
    IBackgroundTask Start(string name);
}

/// <summary>実行中の1つの処理。</summary>
public interface IBackgroundTask : IDisposable
{
    /// <summary>処理の名前</summary>
    string Name { get; }

    /// <summary>進み具合（0～1）。まだ分からなければ null</summary>
    double? Fraction { get; }

    /// <summary>進み具合を知らせる（0～1 に丸める。NaN は「分からない」）。</summary>
    void Report(double fraction);

    /// <summary>
    /// 最後まで終わったことを知らせる（設定がオンでアプリが手前になければ、タスクバーの点滅・Dock で知らせる）。
    /// そのあとの Dispose は何もしない。
    /// </summary>
    void Complete();
}

/// <summary>何もしない窓口（テストや、つないでいないとき）。</summary>
public sealed class NullBackgroundTasks : IBackgroundTasks
{
    /// <summary>共有のインスタンス</summary>
    public static readonly NullBackgroundTasks Instance = new();

    private NullBackgroundTasks()
    {
    }

    /// <inheritdoc />
    public IBackgroundTask Start(string name) => new BackgroundTaskList.Entry(null, name);
}

/// <summary>タスクバー（Mac は Dock）の進み具合の出し方。</summary>
public enum TaskProgressState
{
    /// <summary>出さない（処理がない）</summary>
    None,

    /// <summary>進み具合が分からない（動いていることだけ出す）</summary>
    Indeterminate,

    /// <summary>進み具合を出す</summary>
    Normal,
}

/// <summary>ステータスバーとタスクバーに出す、実行中の処理のまとめ。</summary>
/// <param name="State">出し方</param>
/// <param name="Value">進み具合（0～1。分からないときは 0）</param>
/// <param name="Text">ステータスバーの文（「書き出し 45%」「パート分離…（ほか 1 件）」。処理がなければ空）</param>
public sealed record TaskProgressSummary(TaskProgressState State, double Value, string Text)
{
    /// <summary>処理がないとき</summary>
    public static readonly TaskProgressSummary None = new(TaskProgressState.None, 0, string.Empty);

    /// <summary>Mac の Dock のアイコンに出す文（「45%」、分からないときは「…」、処理がなければ空）</summary>
    public string BadgeText => State switch
    {
        TaskProgressState.Normal => $"{Percent(Value)}%",
        TaskProgressState.Indeterminate => "…",
        _ => string.Empty,
    };

    /// <summary>実行中の処理（始めた順）からまとめを作る。いちばん先に始めたものを出し、ほかは件数だけ。</summary>
    /// <param name="running">実行中の処理</param>
    public static TaskProgressSummary Of(IReadOnlyList<IBackgroundTask> running)
    {
        ArgumentNullException.ThrowIfNull(running);
        if (running.Count == 0)
        {
            return None;
        }

        IBackgroundTask first = running[0];
        string others = running.Count > 1 ? $"（ほか {running.Count - 1} 件）" : string.Empty;
        return first.Fraction is double f
            ? new TaskProgressSummary(TaskProgressState.Normal, f, $"{first.Name} {Percent(f)}%{others}")
            : new TaskProgressSummary(TaskProgressState.Indeterminate, 0, $"{first.Name}…{others}");
    }

    /// <summary>0～1 を 0～100 の整数にする（切り捨て。終わる前に 100% と出さない）。</summary>
    internal static int Percent(double value) => (int)Math.Floor(value * 100);
}

/// <summary>
/// 実行中の処理の一覧（アプリに1つ。App が作ってモードに配り、シェルが表示する）。画面のスレッドから使う。
/// </summary>
public sealed class BackgroundTaskList : IBackgroundTasks
{
    private readonly List<Entry> _running = new();

    /// <summary>実行中の処理（始めた順）</summary>
    public IReadOnlyList<IBackgroundTask> Running => _running;

    /// <summary>今のまとめ</summary>
    public TaskProgressSummary Summary => TaskProgressSummary.Of(_running);

    /// <summary>始まった・進んだ・終わったとき</summary>
    public event EventHandler? Changed;

    /// <summary>処理が最後まで終わったとき（中止・失敗では来ない）。引数は終わった処理</summary>
    public event EventHandler<IBackgroundTask>? Completed;

    /// <inheritdoc />
    public IBackgroundTask Start(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var entry = new Entry(this, name);
        _running.Add(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return entry;
    }

    private void OnReported() => Changed?.Invoke(this, EventArgs.Empty);

    private void OnEnded(Entry entry, bool completed)
    {
        _running.Remove(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        if (completed)
        {
            Completed?.Invoke(this, entry);
        }
    }

    /// <summary>1つの処理（一覧がなければ何も知らせない）。</summary>
    internal sealed class Entry : IBackgroundTask
    {
        private readonly BackgroundTaskList? _owner;
        private bool _ended;

        internal Entry(BackgroundTaskList? owner, string name)
        {
            _owner = owner;
            Name = name;
        }

        /// <inheritdoc />
        public string Name { get; }

        /// <inheritdoc />
        public double? Fraction { get; private set; }

        /// <inheritdoc />
        public void Report(double fraction)
        {
            double? value = double.IsNaN(fraction) ? null : Math.Clamp(fraction, 0, 1);
            if (_ended || value == Fraction)
            {
                return;
            }

            Fraction = value;
            _owner?.OnReported();
        }

        /// <inheritdoc />
        public void Complete() => End(completed: true);

        /// <inheritdoc />
        public void Dispose() => End(completed: false);

        private void End(bool completed)
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            _owner?.OnEnded(this, completed);
        }
    }
}

/// <summary>
/// アプリのアイコン（Mac の Dock）に進み具合を出し、終わったら知らせる OS ごとの部品（Windows はメイン画面のタスクバーで行う）。
/// </summary>
public interface IAppIconProgress
{
    /// <summary>進み具合を出す（処理がなければ消す）。</summary>
    void Show(TaskProgressSummary summary);

    /// <summary>アプリが手前にないときに知らせる（Mac は Dock のアイコンが1回跳ねる）。</summary>
    void RequestAttention();
}

/// <summary>アイコンに何も出さない（Mac 以外・テスト）。</summary>
public sealed class UnsupportedAppIconProgress : IAppIconProgress
{
    /// <summary>共有のインスタンス</summary>
    public static readonly UnsupportedAppIconProgress Instance = new();

    private UnsupportedAppIconProgress()
    {
    }

    /// <inheritdoc />
    public void Show(TaskProgressSummary summary)
    {
    }

    /// <inheritdoc />
    public void RequestAttention()
    {
    }
}
