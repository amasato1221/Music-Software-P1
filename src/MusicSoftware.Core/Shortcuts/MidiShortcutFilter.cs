namespace MusicSoftware.Core.Shortcuts;

/// <summary>MIDI コマンドの判定に使うメッセージの種類</summary>
public enum MidiShortcutEventKind
{
    /// <summary>ノートオン（ベロシティ 1 以上）</summary>
    NoteOn,

    /// <summary>ノートオフ</summary>
    NoteOff,

    /// <summary>コントロールチェンジ</summary>
    ControlChange,

    /// <summary>そのほか（ピッチベンドなど。コマンドには使わない）</summary>
    Other,
}

/// <summary>
/// MIDI の入力からコマンドを見つけて動かし、コマンドに使ったメッセージはモードへ渡さないようにする（詳細設計書 2.8）。
/// MIDI のスレッドから呼ばれるので、中身はロックで守る。コマンドの実行は渡された処理（画面スレッドへ回す）に任せる。
/// 「MIDIで登録」の間は、次のノートオンかコントロールチェンジを登録用に受け取り、モードへは渡さない。
/// </summary>
public sealed class MidiShortcutFilter
{
    /// <summary>コントロールチェンジを「押した」とみなす値</summary>
    public const int PressThreshold = 64;

    private readonly Func<string> _currentMode;
    private readonly Func<ShortcutRouter> _router;
    private readonly Action<string> _execute;
    private readonly Dictionary<(int Channel, int Number), int> _ccValues = new();
    private readonly object _lock = new();
    private Action<MidiTrigger>? _learn;

    /// <summary>作成する。</summary>
    /// <param name="currentMode">表示中のモードIDを返す</param>
    /// <param name="router">今の振り分けを返す</param>
    /// <param name="execute">コマンドIDを受け取って実行する（MIDI のスレッドから呼ばれる）</param>
    public MidiShortcutFilter(Func<string> currentMode, Func<ShortcutRouter> router, Action<string> execute)
    {
        _currentMode = currentMode ?? throw new ArgumentNullException(nameof(currentMode));
        _router = router ?? throw new ArgumentNullException(nameof(router));
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
    }

    /// <summary>登録用に待っているか</summary>
    public bool IsLearning
    {
        get
        {
            lock (_lock)
            {
                return _learn is not null;
            }
        }
    }

    /// <summary>次のノートオン・コントロールチェンジを登録用に受け取る（受け取ったら1回で終わる）。</summary>
    public void BeginLearn(Action<MidiTrigger> onLearned)
    {
        ArgumentNullException.ThrowIfNull(onLearned);
        lock (_lock)
        {
            _learn = onLearned;
        }
    }

    /// <summary>登録用の待ちをやめる。</summary>
    public void CancelLearn()
    {
        lock (_lock)
        {
            _learn = null;
        }
    }

    /// <summary>
    /// MIDI メッセージを調べる。
    /// </summary>
    /// <param name="kind">種類</param>
    /// <param name="channel">チャンネル（0～15）</param>
    /// <param name="number">ノート番号またはコントロール番号</param>
    /// <param name="value">ベロシティまたはコントロール値</param>
    /// <returns>モードへ渡さない（コマンドや登録に使った）場合 true</returns>
    public bool Process(MidiShortcutEventKind kind, int channel, int number, int value)
    {
        if (kind == MidiShortcutEventKind.Other)
        {
            return false;
        }

        MidiTriggerKind triggerKind = kind == MidiShortcutEventKind.ControlChange ? MidiTriggerKind.ControlChange : MidiTriggerKind.Note;
        var trigger = new MidiTrigger(triggerKind, channel, number);
        string? commandId = null;
        lock (_lock)
        {
            if (_learn is not null)
            {
                // 登録はノートを押したときかコントロールチェンジで受け取る（ノートオフは捨てる）
                if (kind != MidiShortcutEventKind.NoteOff)
                {
                    Action<MidiTrigger> learn = _learn;
                    _learn = null;
                    learn(trigger);
                }

                return true;
            }

            ShortcutCommand? command = _router().ResolveMidi(trigger, _currentMode());
            if (command is null)
            {
                return false;
            }

            if (kind == MidiShortcutEventKind.NoteOn)
            {
                commandId = command.Id;
            }
            else if (kind == MidiShortcutEventKind.ControlChange)
            {
                // 64 未満から 64 以上になったときだけ動かす（つまみを回し続けても何度も動かないように）
                int previous = _ccValues.GetValueOrDefault((channel, number));
                _ccValues[(channel, number)] = value;
                if (previous < PressThreshold && value >= PressThreshold)
                {
                    commandId = command.Id;
                }
            }
        }

        if (commandId is not null)
        {
            _execute(commandId);
        }

        return true;
    }
}
