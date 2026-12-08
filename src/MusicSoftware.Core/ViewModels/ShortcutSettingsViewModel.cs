using System.Collections.ObjectModel;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.ViewModels;

/// <summary>キー割り当て画面の1行（1つのコマンド）。</summary>
public sealed class ShortcutRowViewModel : ObservableObject
{
    private string _keyText = string.Empty;
    private string _midiText = string.Empty;
    private bool _isCustomized;

    /// <summary>作成する。</summary>
    public ShortcutRowViewModel(ShortcutCommand command, string scopeName)
    {
        Command = command ?? throw new ArgumentNullException(nameof(command));
        ScopeName = scopeName;
    }

    /// <summary>コマンド</summary>
    public ShortcutCommand Command { get; }

    /// <summary>使える場所の表示名</summary>
    public string ScopeName { get; }

    /// <summary>コマンドの名前</summary>
    public string Name => Command.Name;

    /// <summary>キーの表示</summary>
    public string KeyText
    {
        get => _keyText;
        private set => SetProperty(ref _keyText, value);
    }

    /// <summary>MIDI の表示</summary>
    public string MidiText
    {
        get => _midiText;
        private set => SetProperty(ref _midiText, value);
    }

    /// <summary>初期値から変えているか（一覧で印を出す）</summary>
    public bool IsCustomized
    {
        get => _isCustomized;
        private set
        {
            if (SetProperty(ref _isCustomized, value))
            {
                OnPropertyChanged(nameof(ChangedMark));
            }
        }
    }

    /// <summary>一覧の「変更」列の印（初期値から変えていれば "●"）</summary>
    public string ChangedMark => _isCustomized ? "●" : string.Empty;

    /// <summary>割り当てに合わせて表示を更新する。</summary>
    public void Refresh(ShortcutBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        KeyText = ShortcutBindings.FormatKeys(bindings.KeysOf(Command.Id));
        MidiText = bindings.MidiOf(Command.Id)?.DisplayText ?? "（なし）";
        IsCustomized = bindings.IsKeyCustomized(Command.Id) || bindings.IsMidiCustomized(Command.Id);
    }

    /// <summary>検索の文字を含むか（名前・場所・キー・MIDI。大文字小文字を問わない）。空なら常に true。</summary>
    public bool Matches(string? search) =>
        string.IsNullOrWhiteSpace(search)
        || new[] { Name, ScopeName, KeyText, MidiText }.Any(t => t.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>場所での絞り込みの選択肢。</summary>
/// <param name="Scope">場所（null はすべて）</param>
/// <param name="Name">表示名</param>
public sealed record ShortcutScopeChoice(string? Scope, string Name);

/// <summary>
/// キー割り当て画面（詳細設計書 2.9）。今の割り当ての複製を編集し、OK のときに呼び出し側が
/// <see cref="Bindings"/> をシェルへ戻す。重なるキー・MIDI を登録しようとしたら確認し、
/// 「付け替える」で相手から外して登録、「やめる」で何もしない。
/// </summary>
public sealed class ShortcutSettingsViewModel : ObservableObject
{
    private readonly MidiShortcutFilter? _midi;
    private readonly IUiDispatcher _dispatcher;
    private readonly List<ShortcutRowViewModel> _allRows;
    private ShortcutRowViewModel? _selectedRow;
    private ShortcutScopeChoice _selectedScope;
    private string _searchText = string.Empty;
    private string _message = string.Empty;
    private bool _isCapturingKey;
    private bool _captureAdds;
    private bool _isLearningMidi;
    private Action? _pending;

    /// <summary>作成する。</summary>
    /// <param name="current">今の割り当て（複製して編集する）</param>
    /// <param name="midi">MIDI で登録するときに使う（null なら MIDI の登録はできない）</param>
    /// <param name="dispatcher">MIDI のスレッドから画面スレッドへ戻すため</param>
    public ShortcutSettingsViewModel(ShortcutBindings current, MidiShortcutFilter? midi, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(current);
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _midi = midi;
        Bindings = current.Clone();
        ShortcutCatalog catalog = Bindings.Catalog;
        _allRows = catalog.Commands.Select(c => new ShortcutRowViewModel(c, catalog.ScopeName(c.Scope))).ToList();
        foreach (ShortcutRowViewModel row in _allRows)
        {
            row.Refresh(Bindings);
        }

        ScopeChoices = new[] { new ShortcutScopeChoice(null, "すべて") }
            .Concat(catalog.Commands.Select(c => c.Scope).Distinct().Select(s => new ShortcutScopeChoice(s, catalog.ScopeName(s))))
            .ToList();
        _selectedScope = ScopeChoices[0];
        ApplyFilter();

        CaptureKeyCommand = new RelayCommand(() => StartCapture(adds: false), CanEditRow);
        AddKeyCommand = new RelayCommand(() => StartCapture(adds: true), CanEditRow);
        ClearKeysCommand = new RelayCommand(() => EditSelected(id => Bindings.SetKeys(id, Array.Empty<KeyChord>()), "キーをなしにしました"), CanEditRow);
        LearnMidiCommand = new RelayCommand(StartLearn, () => CanEditRow() && _midi is not null);
        ClearMidiCommand = new RelayCommand(() => EditSelected(id => Bindings.SetMidi(id, null), "MIDI をなしにしました"), CanEditRow);
        ResetRowCommand = new RelayCommand(
            () => EditSelected(
                id =>
                {
                    Bindings.ResetKeys(id);
                    Bindings.SetMidi(id, null);
                },
                "初期値に戻しました"),
            CanEditRow);
        ResetAllCommand = new RelayCommand(ResetAll, () => !HasPendingConflict);
        CancelInputCommand = new RelayCommand(CancelInput, () => IsCapturingKey || IsLearningMidi);
        ConfirmConflictCommand = new RelayCommand(ConfirmConflict, () => HasPendingConflict);
        CancelConflictCommand = new RelayCommand(CancelConflict, () => HasPendingConflict);
    }

    /// <summary>編集中の割り当て（OK のときにシェルへ戻す）</summary>
    public ShortcutBindings Bindings { get; }

    /// <summary>表示中の行（絞り込み後）</summary>
    public ObservableCollection<ShortcutRowViewModel> Rows { get; } = new();

    /// <summary>場所の選択肢（先頭は「すべて」）</summary>
    public IReadOnlyList<ShortcutScopeChoice> ScopeChoices { get; }

    /// <summary>キーを登録（置き換え）</summary>
    public RelayCommand CaptureKeyCommand { get; }

    /// <summary>キーを追加</summary>
    public RelayCommand AddKeyCommand { get; }

    /// <summary>キーをなしにする</summary>
    public RelayCommand ClearKeysCommand { get; }

    /// <summary>MIDI で登録</summary>
    public RelayCommand LearnMidiCommand { get; }

    /// <summary>MIDI をなしにする</summary>
    public RelayCommand ClearMidiCommand { get; }

    /// <summary>選んだ行を初期値に戻す</summary>
    public RelayCommand ResetRowCommand { get; }

    /// <summary>すべて初期値に戻す</summary>
    public RelayCommand ResetAllCommand { get; }

    /// <summary>キー・MIDI の待ちをやめる</summary>
    public RelayCommand CancelInputCommand { get; }

    /// <summary>重なりを付け替えて登録する</summary>
    public RelayCommand ConfirmConflictCommand { get; }

    /// <summary>重なったので登録をやめる</summary>
    public RelayCommand CancelConflictCommand { get; }

    /// <summary>検索の文字</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>場所の絞り込み</summary>
    public ShortcutScopeChoice SelectedScope
    {
        get => _selectedScope;
        set
        {
            if (SetProperty(ref _selectedScope, value ?? ScopeChoices[0]))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>選んでいる行。変えるとキー・MIDI の待ちと確認をやめる。</summary>
    public ShortcutRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
            {
                CancelInput();
                CancelConflict();
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(SelectionHint));
                RaiseCanExecute();
            }
        }
    }

    /// <summary>行を選んでいるか</summary>
    public bool HasSelection => _selectedRow is not null;

    /// <summary>行を選んでいないときの案内（選んでいれば空文字）</summary>
    public string SelectionHint => _selectedRow is null ? "一覧から操作を選んでください" : string.Empty;

    /// <summary>案内・警告の文</summary>
    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    /// <summary>次に押すキーを登録用に待っているか</summary>
    public bool IsCapturingKey
    {
        get => _isCapturingKey;
        private set
        {
            if (SetProperty(ref _isCapturingKey, value))
            {
                RaiseCanExecute();
            }
        }
    }

    /// <summary>MIDI を登録用に待っているか</summary>
    public bool IsLearningMidi
    {
        get => _isLearningMidi;
        private set
        {
            if (SetProperty(ref _isLearningMidi, value))
            {
                RaiseCanExecute();
            }
        }
    }

    /// <summary>重なりの確認中か（「付け替える」「やめる」を出す）</summary>
    public bool HasPendingConflict => _pending is not null;

    /// <summary>
    /// キー登録の待ち中に押されたキーを受け取る（画面から呼ぶ）。
    /// </summary>
    /// <returns>登録用に受け取った（画面の通常のキー処理をしない）場合 true</returns>
    public bool SubmitKey(KeyChord chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        // 待っている間は行が選ばれている（選択を変えると待ちをやめるため）
        if (!IsCapturingKey)
        {
            return false;
        }

        // Ctrl などだけを押した段階では、続けて押すキーを待つ
        if (KeyChord.IsModifierKey(chord.Key))
        {
            return true;
        }

        IsCapturingKey = false;
        ShortcutRowViewModel row = _selectedRow!;
        string id = row.Command.Id;
        if (ShortcutConflicts.FindReserved(Bindings, id, chord) is string reason)
        {
            Message = $"{chord.DisplayText} は割り当てられません（{reason}）";
            return true;
        }

        bool adds = _captureAdds;
        IReadOnlyList<ShortcutCommand> conflicts = ShortcutConflicts.FindKeyConflicts(Bindings, id, chord);
        void Apply()
        {
            foreach (ShortcutCommand other in conflicts)
            {
                Bindings.SetKeys(other.Id, Bindings.KeysOf(other.Id).Where(k => k != chord));
            }

            IEnumerable<KeyChord> keys = adds ? Bindings.KeysOf(id).Append(chord) : new[] { chord };
            Bindings.SetKeys(id, keys);
            Message = $"「{row.Name}」に {chord.DisplayText} を割り当てました";
        }

        Propose(chord.DisplayText, conflicts, Apply);
        return true;
    }

    /// <summary>MIDI 登録の待ち中に受け取ったメッセージを登録する（画面スレッドで呼ぶ）。</summary>
    public void SubmitMidi(MidiTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        // 待っている間は行が選ばれている（選択を変えると待ちをやめるため）
        if (!IsLearningMidi)
        {
            return;
        }

        IsLearningMidi = false;
        ShortcutRowViewModel row = _selectedRow!;
        string id = row.Command.Id;
        IReadOnlyList<ShortcutCommand> conflicts = ShortcutConflicts.FindMidiConflicts(Bindings, id, trigger);
        void Apply()
        {
            foreach (ShortcutCommand other in conflicts)
            {
                Bindings.SetMidi(other.Id, null);
            }

            Bindings.SetMidi(id, trigger);
            Message = $"「{row.Name}」に {trigger.DisplayText} を割り当てました";
        }

        Propose(trigger.DisplayText, conflicts, Apply);
    }

    /// <summary>画面を閉じるときに呼ぶ（MIDI の待ちをやめる）。</summary>
    public void Close() => CancelInput();

    private bool CanEditRow() => _selectedRow is not null && !HasPendingConflict && !IsCapturingKey && !IsLearningMidi;

    private void StartCapture(bool adds)
    {
        _captureAdds = adds;
        IsCapturingKey = true;
        Message = "割り当てるキーを押してください（Ctrl・Shift・Alt と一緒に押せます）";
    }

    private void StartLearn()
    {
        IsLearningMidi = true;
        Message = "MIDI 機器の鍵盤・パッド・ボタン・つまみを動かしてください";
        _midi!.BeginLearn(t => _dispatcher.Post(() => SubmitMidi(t)));
    }

    private void CancelInput()
    {
        if (IsLearningMidi)
        {
            _midi!.CancelLearn();
        }

        if (IsCapturingKey || IsLearningMidi)
        {
            Message = string.Empty;
        }

        IsCapturingKey = false;
        IsLearningMidi = false;
    }

    // 重なりがなければすぐ登録し、あれば確認する
    private void Propose(string inputText, IReadOnlyList<ShortcutCommand> conflicts, Action apply)
    {
        if (conflicts.Count == 0)
        {
            apply();
            RefreshRows();
            return;
        }

        string others = string.Join("、", conflicts.Select(c => $"「{c.Name}」（{Bindings.Catalog.ScopeName(c.Scope)}）"));
        Message = $"{inputText} は {others} で使っています。付け替えますか？";
        SetPending(() =>
        {
            apply();
            RefreshRows();
        });
    }

    private void ConfirmConflict()
    {
        Action? pending = _pending;
        SetPending(null);
        pending?.Invoke();
    }

    private void CancelConflict()
    {
        if (_pending is null)
        {
            return;
        }

        SetPending(null);
        Message = "登録をやめました";
    }

    private void SetPending(Action? pending)
    {
        _pending = pending;
        OnPropertyChanged(nameof(HasPendingConflict));
        RaiseCanExecute();
    }

    private void EditSelected(Action<string> edit, string message)
    {
        edit(_selectedRow!.Command.Id);
        RefreshRows();
        Message = message;
    }

    private void ResetAll()
    {
        CancelInput();
        Bindings.ResetAll();
        RefreshRows();
        Message = "すべて初期値に戻しました";
    }

    private void RefreshRows()
    {
        foreach (ShortcutRowViewModel row in _allRows)
        {
            row.Refresh(Bindings);
        }
    }

    private void ApplyFilter()
    {
        // 一覧を作り直すと画面の選択も外れるので、先に外しておく
        SelectedRow = null;
        Rows.Clear();
        foreach (ShortcutRowViewModel row in _allRows.Where(r => (_selectedScope.Scope is null || r.Command.Scope == _selectedScope.Scope) && r.Matches(_searchText)))
        {
            Rows.Add(row);
        }
    }

    private void RaiseCanExecute()
    {
        foreach (RelayCommand command in new[]
        {
            CaptureKeyCommand, AddKeyCommand, ClearKeysCommand, LearnMidiCommand, ClearMidiCommand, ResetRowCommand,
            ResetAllCommand, CancelInputCommand, ConfirmConflictCommand, CancelConflictCommand,
        })
        {
            command.RaiseCanExecuteChanged();
        }
    }
}
