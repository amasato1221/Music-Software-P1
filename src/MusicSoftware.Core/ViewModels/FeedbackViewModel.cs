using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Feedback;

namespace MusicSoftware.Core.ViewModels;

/// <summary>意見の種類の選択肢（画面のラジオボタン用）。</summary>
/// <param name="Kind">種類</param>
/// <param name="Label">表示名</param>
public sealed record FeedbackKindOption(FeedbackKind Kind, string Label);

/// <summary>
/// 「意見・要望を送る」画面。
/// 送信ボタンを押したことを、その1件を送る同意とみなす（不具合の自動送信の同意とは別）。
/// 送れなかったときは入力内容を残す。
/// </summary>
public sealed class FeedbackViewModel : ObservableObject
{
    private readonly IFeedbackSender _sender;
    private readonly FeedbackSession _session;
    private readonly PrivacyScrubber _scrubber;
    private readonly Func<string?> _readLog;
    private FeedbackKindOption _selectedKind;
    private string _message = string.Empty;
    private string _name = string.Empty;
    private string _email = string.Empty;
    private bool _includeLog = true;
    private bool _includeScreenshot;
    private bool _isSending;
    private bool _isSent;
    private string _statusText = string.Empty;

    /// <summary>作成する。</summary>
    /// <param name="sender">送り先</param>
    /// <param name="session">この起動で送った数</param>
    /// <param name="scrubber">個人情報を伏せる処理</param>
    /// <param name="readLog">今日のログを読む（送るときに読む。読めなければ null）</param>
    /// <param name="screenshot">画面を開く前に撮ったアプリの画面（PNG。撮れなければ null）</param>
    public FeedbackViewModel(IFeedbackSender sender, FeedbackSession session, PrivacyScrubber scrubber, Func<string?> readLog, byte[]? screenshot)
    {
        _sender = sender ?? throw new ArgumentNullException(nameof(sender));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _scrubber = scrubber ?? throw new ArgumentNullException(nameof(scrubber));
        _readLog = readLog ?? throw new ArgumentNullException(nameof(readLog));
        Screenshot = screenshot is { Length: > 0 } ? screenshot : null;
        Kinds = Enum.GetValues<FeedbackKind>().Select(k => new FeedbackKindOption(k, FeedbackPolicy.KindLabel(k))).ToArray();
        _selectedKind = Kinds[0];
        SendCommand = new RelayCommand(() => _ = SendAsync(), CanSend);
    }

    /// <summary>送れたときに起きる（画面を閉じる合図）。</summary>
    public event EventHandler? Sent;

    /// <summary>種類の選択肢</summary>
    public IReadOnlyList<FeedbackKindOption> Kinds { get; }

    /// <summary>選んだ種類</summary>
    public FeedbackKindOption SelectedKind
    {
        get => _selectedKind;
        set => SetProperty(ref _selectedKind, value ?? Kinds[0]);
    }

    /// <summary>本文</summary>
    public string Message
    {
        get => _message;
        set
        {
            if (SetProperty(ref _message, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(MessageLengthText));
                SendCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>本文の文字数の表示（例「12 / 4000」）</summary>
    public string MessageLengthText => $"{Message.Trim().Length} / {FeedbackPolicy.MaxMessageLength}";

    /// <summary>名前（任意）</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value ?? string.Empty);
    }

    /// <summary>メールアドレス（任意。返信がほしいときだけ）</summary>
    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value ?? string.Empty);
    }

    /// <summary>直近のログを添えるか（初期値 オン）</summary>
    public bool IncludeLog
    {
        get => _includeLog;
        set => SetProperty(ref _includeLog, value);
    }

    /// <summary>アプリの画面の画像を添えるか（初期値 オフ）</summary>
    public bool IncludeScreenshot
    {
        get => _includeScreenshot;
        set => SetProperty(ref _includeScreenshot, value && HasScreenshot);
    }

    /// <summary>画面の画像（撮れなかったときは null）</summary>
    public byte[]? Screenshot { get; }

    /// <summary>画面の画像があるか（ないときは「画像を添える」を押せない）</summary>
    public bool HasScreenshot => Screenshot is not null;

    /// <summary>送信中か</summary>
    public bool IsSending
    {
        get => _isSending;
        private set
        {
            // 送信の前後で必ず値が変わる（送信中は SendAsync に入れない）ので、毎回通知する
            SetProperty(ref _isSending, value);
            SendCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>送れたか</summary>
    public bool IsSent
    {
        get => _isSent;
        private set => SetProperty(ref _isSent, value);
    }

    /// <summary>画面下の案内（入力の問題・送信の結果）</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>送るボタン</summary>
    public RelayCommand SendCommand { get; }

    /// <summary>送る。入力に問題があれば理由を表示して送らない。</summary>
    /// <returns>送れたら true</returns>
    public async Task<bool> SendAsync()
    {
        if (!CanSend())
        {
            return false;
        }

        FeedbackProblem problem = FeedbackPolicy.Validate(Message, Name, Email, _session.SentCount);
        if (problem != FeedbackProblem.None)
        {
            StatusText = FeedbackPolicy.Describe(problem);
            return false;
        }

        IsSending = true;
        StatusText = "送信しています…";
        bool ok;
        try
        {
            FeedbackRequest request = FeedbackPolicy.Build(
                SelectedKind.Kind,
                Message,
                Name,
                Email,
                IncludeLog,
                IncludeLog ? _readLog() : null,
                IncludeScreenshot,
                Screenshot,
                _scrubber);
            ok = await _sender.SendAsync(request);
        }
        catch (Exception)
        {
            // 送り先は例外を投げない決まりだが、念のため送れなかった扱いにする
            ok = false;
        }
        finally
        {
            IsSending = false;
        }

        if (!ok)
        {
            StatusText = "送信できませんでした。インターネットの接続を確かめて、もう一度お試しください（入力した内容は残っています）";
            return false;
        }

        _session.MarkSent();
        IsSent = true;
        StatusText = "送信しました。ご意見ありがとうございます";
        Sent?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool CanSend() => !IsSending && !IsSent && !string.IsNullOrWhiteSpace(Message);
}
