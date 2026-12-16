using MusicSoftware.Core.Help;

namespace MusicSoftware.Core.ViewModels;

/// <summary>「機能を探す」の一覧の1行。</summary>
/// <param name="Entry">機能</param>
/// <param name="Name">名前</param>
/// <param name="Detail">場所の名前と説明（「シーケンサー：ファイル ▾ → 音声に書き出し…」など）</param>
/// <param name="KeyText">今のキー（なしは空文字）</param>
public sealed record FeatureSearchRow(FeatureEntry Entry, string Name, string Detail, string KeyText)
{
    /// <summary>選ぶと実行するか（false は場所を示す）</summary>
    public bool Runs => Entry.CommandId is not null;

    /// <summary>選んだときの動き（「実行」「場所を示す」）</summary>
    public string ActionText => Runs ? "実行" : "場所を示す";
}

/// <summary>
/// 「機能を探す」の窓（W-19、Issue #191）。入れた言葉で一覧を絞り込み、↑↓で選び、Enter で選んだ機能を返す。
/// </summary>
public sealed class FeatureSearchViewModel : ObservableObject
{
    private readonly IReadOnlyList<FeatureEntry> _entries;
    private readonly string? _currentModeId;
    private readonly Func<string, string> _scopeName;
    private readonly Func<string, string> _keyText;
    private string _query = string.Empty;
    private IReadOnlyList<FeatureSearchRow> _results = Array.Empty<FeatureSearchRow>();
    private int _selectedIndex = -1;

    /// <summary>作成する。</summary>
    /// <param name="entries">機能の一覧</param>
    /// <param name="currentModeId">表示中のモードID（並びで先にする）</param>
    /// <param name="scopeName">場所の表示名</param>
    /// <param name="keyText">コマンドIDから今のキーの表記（なしは空文字）</param>
    public FeatureSearchViewModel(IReadOnlyList<FeatureEntry> entries, string? currentModeId, Func<string, string> scopeName, Func<string, string> keyText)
    {
        _entries = entries ?? throw new ArgumentNullException(nameof(entries));
        _scopeName = scopeName ?? throw new ArgumentNullException(nameof(scopeName));
        _keyText = keyText ?? throw new ArgumentNullException(nameof(keyText));
        _currentModeId = currentModeId;
        Refresh();
    }

    /// <summary>入れた言葉（変えると絞り込み直し、先頭を選ぶ）</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                Refresh();
            }
        }
    }

    /// <summary>絞り込んだ結果</summary>
    public IReadOnlyList<FeatureSearchRow> Results
    {
        get => _results;
        private set
        {
            _results = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(CountText));
        }
    }

    /// <summary>結果があるか（なければ「見つかりません」を出す）</summary>
    public bool HasResults => _results.Count > 0;

    /// <summary>件数の表示</summary>
    public string CountText => _results.Count > 0 ? $"{_results.Count} 件" : "見つかりません。別の言葉（「録音」「書き出し」など）で探してください。";

    /// <summary>選んでいる行の番号（なしは -1。範囲外は端にそろえる）</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = _results.Count == 0 ? -1 : Math.Clamp(value, 0, _results.Count - 1);
            if (SetProperty(ref _selectedIndex, clamped))
            {
                OnPropertyChanged(nameof(SelectedRow));
            }
        }
    }

    /// <summary>選んでいる行（なしは null）</summary>
    public FeatureSearchRow? SelectedRow => _selectedIndex >= 0 ? _results[_selectedIndex] : null;

    /// <summary>選ぶ行を動かす（↑ は -1、↓ は +1。端で止まる）。</summary>
    public void MoveSelection(int step)
    {
        if (_results.Count > 0)
        {
            SelectedIndex = _selectedIndex + step;
        }
    }

    private void Refresh()
    {
        Results = FeatureSearch.Filter(_entries, _query, _currentModeId, _scopeName)
            .Select(e => new FeatureSearchRow(
                e,
                e.Name,
                $"{_scopeName(e.Scope)}：{e.Description}",
                e.CommandId is null ? string.Empty : _keyText(e.CommandId)))
            .ToList();
        _selectedIndex = -2;   // 同じ番号でも知らせるため、いったん外す
        SelectedIndex = 0;
    }
}
