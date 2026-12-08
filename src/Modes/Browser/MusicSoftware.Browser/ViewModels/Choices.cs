using MusicSoftware.Core.Assets;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Browser.ViewModels;

/// <summary>種類の選択肢（null は「すべて」または「自動判定」）。</summary>
/// <param name="Label">表示名</param>
/// <param name="Kind">種類</param>
public sealed record KindChoice(string Label, AssetKind? Kind)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>タグの絞り込み1つ分（チェックすると、そのタグが付いたものだけを出す）。</summary>
public sealed class TagFilterViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _isChecked;

    /// <summary>作成する。</summary>
    public TagFilterViewModel(string name, bool isChecked, Action changed)
    {
        Name = name;
        _isChecked = isChecked;
        _changed = changed;
    }

    /// <summary>タグ</summary>
    public string Name { get; }

    /// <summary>絞り込みに使うか</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value))
            {
                _changed();
            }
        }
    }
}

/// <summary>読み込みボタン1つ分。</summary>
public sealed class LoadActionViewModel
{
    /// <summary>作成する。</summary>
    public LoadActionViewModel(string label, Action execute)
    {
        Label = label;
        Command = new RelayCommand(execute);
    }

    /// <summary>ボタンの文字</summary>
    public string Label { get; }

    /// <summary>読み込む</summary>
    public RelayCommand Command { get; }
}
