using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// ステータスバーのお知らせ（詳細設計書 2.24）。情報は <see cref="StatusDuration"/> で消え、注意と失敗は × で閉じるまで残す。
/// 表示したお知らせはすべて <see cref="StatusHistory"/> に残し、まだ見ていない注意・失敗の件数をステータスバーに出す。
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>情報のお知らせを表示しておく時間</summary>
    public static readonly TimeSpan StatusDuration = TimeSpan.FromSeconds(5);

    private StatusNotice? _currentStatus;
    private DateTimeOffset _statusExpiry;
    private bool _currentStatusUnread;
    private int _unreadAlertCount;

    /// <summary>お知らせの履歴（新しい順、直近50件）</summary>
    public StatusHistory StatusHistory { get; } = new();

    /// <summary>表示中のお知らせ（なければ null）</summary>
    public StatusNotice? CurrentStatus => _currentStatus;

    /// <summary>ステータスバーのメッセージ（なければ空文字）</summary>
    public string StatusMessage => _currentStatus?.Message ?? string.Empty;

    /// <summary>表示中のお知らせの種類（なければ情報）</summary>
    public StatusKind StatusKind => _currentStatus?.Kind ?? StatusKind.Info;

    /// <summary>表示中のお知らせの記号（情報・なしは空文字）</summary>
    public string StatusIcon => StatusNotice.KindIcon(StatusKind);

    /// <summary>表示中のお知らせを読み上げるときの名前（「失敗: 〜」。情報は文だけ）</summary>
    public string StatusAccessibleText => StatusKind == StatusKind.Info
        ? StatusMessage
        : $"{StatusNotice.KindText(StatusKind)}: {StatusMessage}";

    /// <summary>× で閉じるまで残るお知らせを表示中か（× ボタンの表示）</summary>
    public bool IsStatusSticky => _currentStatus is { IsSticky: true };

    /// <summary>表示中のお知らせのボタンの文字（なければ空文字）</summary>
    public string StatusActionLabel => _currentStatus?.Action?.Label ?? string.Empty;

    /// <summary>表示中のお知らせにボタンがあるか</summary>
    public bool HasStatusAction => _currentStatus?.Action is not null;

    /// <summary>履歴をまだ開いていない注意・失敗の件数</summary>
    public int UnreadAlertCount
    {
        get => _unreadAlertCount;
        private set
        {
            if (SetProperty(ref _unreadAlertCount, value))
            {
                OnPropertyChanged(nameof(HasUnreadAlerts));
                OnPropertyChanged(nameof(UnreadAlertText));
            }
        }
    }

    /// <summary>見ていない注意・失敗があるか（件数の表示）</summary>
    public bool HasUnreadAlerts => _unreadAlertCount > 0;

    /// <summary>件数の表示（「⚠ 2」）。なければ空文字</summary>
    public string UnreadAlertText => _unreadAlertCount > 0 ? $"⚠ {_unreadAlertCount}" : string.Empty;

    /// <summary>表示中のお知らせを閉じる（×）</summary>
    public RelayCommand DismissStatusCommand { get; private set; } = null!;

    /// <summary>表示中のお知らせのボタンを押す</summary>
    public RelayCommand RunStatusActionCommand { get; private set; } = null!;

    /// <summary>お知らせの履歴を開く（ステータスバーのお知らせ・件数を押したとき、メニュー）</summary>
    public RelayCommand ShowStatusHistoryCommand { get; private set; } = null!;

    /// <summary>お知らせの履歴の窓を開く（画面側が受け取って開く）</summary>
    public event EventHandler? StatusHistoryRequested;

    private void InitializeStatusCommands()
    {
        DismissStatusCommand = new RelayCommand(DismissStatus, () => IsStatusSticky);
        RunStatusActionCommand = new RelayCommand(RunStatusAction, () => HasStatusAction);
        ShowStatusHistoryCommand = new RelayCommand(() =>
        {
            MarkStatusHistoryRead();
            StatusHistoryRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <inheritdoc />
    public void Report(string message) => Report(new StatusNotice(message ?? string.Empty));

    /// <inheritdoc />
    public void Report(StatusNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (string.IsNullOrEmpty(notice.Message))
        {
            // 空の文は「消す」とみなし、履歴にも残さない
            SetCurrentStatus(null, unread: false);
            return;
        }

        DateTimeOffset now = _time.GetUtcNow();
        StatusHistory.Add(new StatusHistoryEntry(now, notice));
        if (notice.IsSticky)
        {
            _statusExpiry = DateTimeOffset.MaxValue;
            UnreadAlertCount++;
            Log(notice);
        }
        else
        {
            _statusExpiry = now + StatusDuration;
        }

        SetCurrentStatus(notice, unread: notice.IsSticky);
    }

    /// <summary>一定間隔（画面のタイマー）で呼び、表示時間を過ぎた情報のお知らせを消す（注意・失敗は消さない）。</summary>
    public void ClearExpiredStatus()
    {
        if (_currentStatus is not null && _time.GetUtcNow() >= _statusExpiry)
        {
            SetCurrentStatus(null, unread: false);
        }
    }

    /// <summary>表示中のお知らせを閉じる。見ていない件数に数えていたものなら1つ減らす。</summary>
    public void DismissStatus()
    {
        if (_currentStatusUnread)
        {
            UnreadAlertCount--;
        }

        SetCurrentStatus(null, unread: false);
    }

    /// <summary>履歴を見たことにする（見ていない件数を 0 にする）。</summary>
    public void MarkStatusHistoryRead()
    {
        UnreadAlertCount = 0;
        _currentStatusUnread = false;
    }

    // お知らせを閉じてからボタンの処理をする（処理が新しいお知らせを出してもよい）。
    // コマンドはボタンつきのお知らせを表示中のときだけ押せる
    private void RunStatusAction()
    {
        StatusAction action = _currentStatus!.Action!;
        DismissStatus();
        action.Execute();
    }

    private void Log(StatusNotice notice)
    {
        string text = notice.Detail is null ? $"お知らせ: {notice.Message}" : $"お知らせ: {notice.Message}\n{notice.Detail}";
        if (notice.Kind == StatusKind.Error)
        {
            _logger.Error(text);
        }
        else
        {
            _logger.Warn(text);
        }
    }

    private void SetCurrentStatus(StatusNotice? notice, bool unread)
    {
        _currentStatusUnread = unread;
        if (ReferenceEquals(_currentStatus, notice))
        {
            return;
        }

        _currentStatus = notice;
        OnPropertyChanged(nameof(CurrentStatus));
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(StatusIcon));
        OnPropertyChanged(nameof(StatusAccessibleText));
        OnPropertyChanged(nameof(IsStatusSticky));
        OnPropertyChanged(nameof(StatusActionLabel));
        OnPropertyChanged(nameof(HasStatusAction));
        DismissStatusCommand.RaiseCanExecuteChanged();
        RunStatusActionCommand.RaiseCanExecuteChanged();
    }
}
