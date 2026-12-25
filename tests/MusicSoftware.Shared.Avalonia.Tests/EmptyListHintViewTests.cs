using System.Collections.ObjectModel;
using System.Windows.Input;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.Shared.Avalonia.Tests;

/// <summary>一覧が空のときの案内の部品（Issue #190）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.37。</summary>
public class EmptyListHintViewTests
{
    private static readonly EmptyListHint WithButton = new("空です", "追加");
    private static readonly EmptyListHint TextOnly = new("空です");

    [Fact]
    public void 案内がなければ出さない() => Ui.Run(() =>
    {
        var view = new EmptyListHintView();
        Assert.False(view.IsShowing);
        Assert.Equal("", view.MessageText);
        Assert.False(view.ActionButton.IsVisible);
    });

    [Fact]
    public void 一覧を渡さず案内があれば出す_ボタンの名前があればボタンも() => Ui.Run(() =>
    {
        var view = new EmptyListHintView { Hint = WithButton };
        Assert.True(view.IsShowing);
        Assert.Equal("空です", view.MessageText);
        Assert.True(view.ActionButton.IsVisible);
        Assert.Equal("追加", view.ActionButton.Content);

        view.Hint = TextOnly;
        Assert.True(view.IsShowing);
        Assert.False(view.ActionButton.IsVisible);

        view.Hint = null;
        Assert.False(view.IsShowing);
    });

    [Fact]
    public void 一覧が増減すると出したり消したりする() => Ui.Run(() =>
    {
        var items = new ObservableCollection<string>();
        var view = new EmptyListHintView { Items = items, Hint = WithButton };
        using var w = new TestWindow(view);
        Assert.True(view.IsShowing);

        items.Add("a");
        Assert.False(view.IsShowing);
        Assert.False(view.ActionButton.IsVisible);

        items.Clear();
        Assert.True(view.IsShowing);
        w.Render();
    });

    [Fact]
    public void 一覧を入れ替えると前の一覧の変化は見ない() => Ui.Run(() =>
    {
        var first = new ObservableCollection<string>();
        var second = new ObservableCollection<string> { "a" };
        var view = new EmptyListHintView { Items = first, Hint = TextOnly };
        Assert.True(view.IsShowing);

        view.Items = second;
        Assert.False(view.IsShowing);
        first.Add("x");
        first.Clear();
        Assert.False(view.IsShowing);

        // 変化を知らせない一覧（配列）でも件数で決める。null に戻すと一覧なし＝0件
        view.Items = Array.Empty<string>();
        Assert.True(view.IsShowing);
        view.Items = null;
        Assert.True(view.IsShowing);
    });

    [Fact]
    public void ボタンを押すとコマンドを実行する() => Ui.Run(() =>
    {
        int runs = 0;
        var command = new TestCommand(() => runs++);
        var view = new EmptyListHintView { Hint = WithButton, Command = command };
        Assert.Same(command, view.Command);
        Assert.Same(command, view.ActionButton.Command);
        view.ActionButton.Command!.Execute(null);
        Assert.Equal(1, runs);

        view.Command = null;
        Assert.Null(view.ActionButton.Command);
    });

    [Fact]
    public void 文はクリックを通す() => Ui.Run(() =>
    {
        var view = new EmptyListHintView { Hint = TextOnly };
        Assert.False(view.Children[0].IsHitTestVisible);
        Assert.Null(view.Background);
    });

    private sealed class TestCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => action();
    }
}
