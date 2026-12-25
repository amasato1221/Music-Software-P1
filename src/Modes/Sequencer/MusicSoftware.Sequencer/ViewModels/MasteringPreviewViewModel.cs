using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// マスタリングの試聴（ミキサー画面の上の行）。再生音のマスターの後に、書き出しと同じマスタリング補助をかける。
/// 目標の音量に合わせるには曲全体の解析が要るので、裏で曲全体を一度鳴らして解析し、その結果の固定の設定でかける。
/// 解析するのは「試聴をオンにしたとき」「曲を変えた後に再生を始めたとき」「キャラクター等を変えたとき」。
/// 解析中は前回の結果で鳴らし、初めてのときは素通しにする。設定（キャラクター・かかり具合・目標）は書き出しダイアログと共有する。
/// </summary>
public sealed class MasteringPreviewViewModel : ObservableObject, IDisposable
{
    private readonly SequencerSettings _settings;
    private readonly Func<string> _projectKey;
    private readonly RenderMix _render;
    private readonly PlanMix _plan;
    private readonly Action<MasteringSettings?> _apply;
    private readonly Func<Action<double>, IProgress<double>> _createProgress;
    private readonly Action<Exception>? _onError;
    private Choice<MasteringCharacter> _character;
    private int _amount;
    private Choice<double> _target;
    private bool _isAnalyzing;
    private double _progress;
    private string? _error;
    private CancellationTokenSource? _cts;
    private Task _running = Task.CompletedTask;
    private RenderedMix? _mix;
    private string? _mixKey;
    private string? _runningKey;
    private MasteringOptions? _currentOptions;
    private bool _disposed;

    /// <summary>作成する。</summary>
    /// <param name="settings">シーケンサーの設定（書き出しダイアログと共有）</param>
    /// <param name="projectKey">今の曲を表す文字列（同じなら解析し直さない。画面のスレッドで呼ぶ）</param>
    /// <param name="render">曲を鳴らして解析する（重い。裏で動かす）</param>
    /// <param name="plan">解析の結果から設定を決める（裏で動かす）</param>
    /// <param name="apply">再生に設定を反映する（null ならかけない）</param>
    /// <param name="createProgress">進捗を画面のスレッドへ渡す部品を作る（null なら <see cref="Progress{T}"/>）</param>
    /// <param name="onError">解析に失敗したときに記録する（null なら記録しない）</param>
    public MasteringPreviewViewModel(
        SequencerSettings settings,
        Func<string> projectKey,
        RenderMix render,
        PlanMix plan,
        Action<MasteringSettings?> apply,
        Func<Action<double>, IProgress<double>>? createProgress = null,
        Action<Exception>? onError = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _projectKey = projectKey ?? throw new ArgumentNullException(nameof(projectKey));
        _render = render ?? throw new ArgumentNullException(nameof(render));
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _createProgress = createProgress ?? (report => new Progress<double>(report));
        _onError = onError;
        Characters = Enum.GetValues<MasteringCharacter>().Select(c => new Choice<MasteringCharacter>(c, ExportOptions.LabelOf(c))).ToList();
        Targets = MasteringPlanner.Targets.Select(t => new Choice<double>(t, ExportDialogViewModel.TargetLabel(t))).ToList();
        (_character, _amount, _target) = ReadOptions();
    }

    /// <summary>曲を鳴らして解析する処理。</summary>
    public delegate Task<RenderedMix> RenderMix(string projectKey, IProgress<double> progress, CancellationToken token);

    /// <summary>解析の結果と設定から、試聴にかける設定を決める処理。</summary>
    public delegate Task<MasteringSettings> PlanMix(RenderedMix mix, MasteringOptions options, CancellationToken token);

    /// <summary>キャラクターの一覧</summary>
    public IReadOnlyList<Choice<MasteringCharacter>> Characters { get; }

    /// <summary>目標ラウドネスの一覧</summary>
    public IReadOnlyList<Choice<double>> Targets { get; }

    /// <summary>試聴するか（設定に保存する）</summary>
    public bool IsEnabled
    {
        get => _settings.MasteringPreviewEnabled;
        set
        {
            if (_settings.MasteringPreviewEnabled == value)
            {
                return;
            }

            _settings.MasteringPreviewEnabled = value;
            OnPropertyChanged();
            if (value)
            {
                // 前回と同じ設定の結果があればすぐ鳴らし、曲が変わっていれば解析し直す
                if (Current is not null && _currentOptions == Options)
                {
                    _apply(Current);
                }

                _ = RefreshAsync();
            }
            else
            {
                _cts?.Cancel();
                _apply(null);
            }

            OnStatusChanged();
        }
    }

    /// <summary>キャラクター</summary>
    public Choice<MasteringCharacter> Character
    {
        get => _character;
        set
        {
            if (value is not null && SetProperty(ref _character, value))
            {
                _settings.MasteringCharacter = value.Value.ToString();
                OnOptionsChanged();
            }
        }
    }

    /// <summary>かかり具合（0～100%）</summary>
    public int Amount
    {
        get => _amount;
        set
        {
            int clamped = Math.Clamp(value, 0, 100);
            if (SetProperty(ref _amount, clamped))
            {
                _settings.MasteringAmount = clamped;
                OnPropertyChanged(nameof(AmountText));
                OnOptionsChanged();
            }
        }
    }

    /// <summary>かかり具合の表示</summary>
    public string AmountText => $"{_amount}%";

    /// <summary>目標ラウドネス</summary>
    public Choice<double> Target
    {
        get => _target;
        set
        {
            if (value is not null && SetProperty(ref _target, value))
            {
                _settings.MasteringTargetLufs = value.Value;
                OnOptionsChanged();
            }
        }
    }

    /// <summary>今の設定</summary>
    public MasteringOptions Options => new(_character.Value, _amount / 100.0, _target.Value);

    /// <summary>解析中か</summary>
    public bool IsAnalyzing
    {
        get => _isAnalyzing;
        private set
        {
            if (SetProperty(ref _isAnalyzing, value))
            {
                OnStatusChanged();
            }
        }
    }

    /// <summary>解析の進み具合（0～1）</summary>
    public double Progress
    {
        get => _progress;
        private set
        {
            if (SetProperty(ref _progress, value))
            {
                OnStatusChanged();
            }
        }
    }

    /// <summary>今かけている設定（まだなければ null）</summary>
    public MasteringSettings? Current { get; private set; }

    /// <summary>状態の説明（画面に出す）</summary>
    public string Status
    {
        get
        {
            if (!IsEnabled)
            {
                return "オフ（再生音はそのまま）";
            }

            if (_error is not null)
            {
                return _error;
            }

            if (IsAnalyzing)
            {
                string fallback = Current is null ? "終わるまでは素通し" : "終わるまでは前回の解析で試聴";
                return $"曲を解析中… {(int)Math.Round(Progress * 100)}%（{fallback}）";
            }

            if (Current is null)
            {
                return "再生すると曲を解析して試聴します";
            }

            return Describe(Current);
        }
    }

    /// <summary>試聴している設定を文にする。</summary>
    internal static string Describe(MasteringSettings settings)
    {
        MasteringPlan plan = settings.Plan;
        if (double.IsNegativeInfinity(plan.GoalLufs))
        {
            return "試聴中（無音のため調整なし）";
        }

        return $"試聴中：低域 {Signed(plan.LowShelfDb)}dB、高域 {Signed(plan.HighShelfDb)}dB、音量 {Signed(settings.MakeupGainDb)}dB";
    }

    /// <summary>
    /// 再生（録音）を始める直前に呼ぶ。試聴中で、曲が前回の解析から変わっていれば解析し直す
    /// （同じ曲を解析中なら何もしない）。
    /// </summary>
    public void OnPlaybackStarting()
    {
        if (!IsEnabled)
        {
            return;
        }

        string key = _projectKey();
        if (key == _mixKey || key == _runningKey)
        {
            return;
        }

        _ = RefreshAsync(key);
    }

    /// <summary>設定から読み直す（書き出しダイアログで変えた後に呼ぶ）。変わっていて試聴中なら決め直す。</summary>
    public void ReloadSettings()
    {
        (Choice<MasteringCharacter> character, int amount, Choice<double> target) = ReadOptions();
        bool changed = character != _character || amount != _amount || target != _target;
        _character = character;
        _amount = amount;
        _target = target;
        if (changed)
        {
            OnPropertyChanged(nameof(Character));
            OnPropertyChanged(nameof(Amount));
            OnPropertyChanged(nameof(AmountText));
            OnPropertyChanged(nameof(Target));
            OnOptionsChanged();
        }
    }

    /// <summary>
    /// 解析し直す（前の解析は取り消し、終わるのを待ってから始める）。曲が前回と同じなら鳴らし直しは省き、設定だけ決め直す。
    /// </summary>
    /// <param name="key">今の曲を表す文字列（null なら取り直す）</param>
    public Task RefreshAsync(string? key = null)
    {
        _cts?.Cancel();
        if (!IsEnabled || _disposed)
        {
            return _running;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        key ??= _projectKey();
        _runningKey = key;
        _error = null;
        _running = RunAsync(_running, key, Options, cts);
        return _running;
    }

    /// <summary>今の解析が終わるのを待つ（テスト用。取り消し・失敗でも例外にしない）</summary>
    internal Task WhenIdle => _running;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        _running.ContinueWith(_ => DisposeMix(_mix), TaskScheduler.Default);
    }

    private async Task RunAsync(Task previous, string key, MasteringOptions options, CancellationTokenSource cts)
    {
        // 前の解析が作業用ファイルを使い終わるまで待つ（RunAsync は例外を外に出さない）
        await previous;
        CancellationToken token = cts.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            if (_mix is null || _mixKey != key)
            {
                Progress = 0;
                IsAnalyzing = true;
                RenderedMix mix = await _render(key, _createProgress(p =>
                {
                    if (ReferenceEquals(_cts, cts))
                    {
                        Progress = p;
                    }
                }), token);
                if (token.IsCancellationRequested)
                {
                    DisposeMix(mix);
                    return;
                }

                DisposeMix(_mix);
                _mix = mix;
                _mixKey = key;
            }

            MasteringSettings settings = await _plan(_mix, options, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            Current = settings;
            _currentOptions = options;
            _apply(settings);
        }
        catch (OperationCanceledException)
        {
            // 取り消した（次の解析か、試聴のオフ）
        }
        catch (Exception ex)
        {
            // 解析に失敗しても再生は止めない（前回の結果か素通しのまま）
            _onError?.Invoke(ex);
            if (ReferenceEquals(_cts, cts))
            {
                _error = FailureExplainer.Short("解析できませんでした", ex);
            }
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _runningKey = null;
                IsAnalyzing = false;
                OnStatusChanged();
            }
        }
    }

    private void OnOptionsChanged()
    {
        if (IsEnabled)
        {
            _ = RefreshAsync();
        }

        OnStatusChanged();
    }

    private void OnStatusChanged() => OnPropertyChanged(nameof(Status));

    private (Choice<MasteringCharacter> Character, int Amount, Choice<double> Target) ReadOptions() =>
        (Characters.FirstOrDefault(c => c.Value.ToString() == _settings.MasteringCharacter) ?? Characters[0],
         Math.Clamp(_settings.MasteringAmount, 0, 100),
         Targets.FirstOrDefault(t => t.Value == _settings.MasteringTargetLufs) ?? Targets[0]);

    private static void DisposeMix(RenderedMix? mix)
    {
        try
        {
            mix?.Dispose();
        }
        catch (IOException)
        {
            // 作業用ファイルが消せなくても動作には関係しない（OS の一時フォルダに残るだけ）
        }
        catch (UnauthorizedAccessException)
        {
            // 同上
        }
    }

    private static string Signed(double value) => value.ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture);
}
