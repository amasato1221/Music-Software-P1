using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using MusicSoftware.Core.Help;
using MusicSoftware.Shared.Wpf.Controls;

namespace MusicSoftware.Shared.Wpf.Tests;

/// <summary>一覧が空のときの案内の部品（Issue #190、WPF 版）のテスト。docs/tests/共通基盤_テスト仕様書.md 3.37。</summary>
public class EmptyListHintViewTests
{
    private static readonly EmptyListHint WithButton = new("空です", "追加");
    private static readonly EmptyListHint TextOnly = new("空です");

    [Fact]
    public void 案内がなければ出さない() => Sta.Run(() =>
    {
        var view = new EmptyListHintView();
        Assert.False(view.IsShowing);
        Assert.Equal("", view.MessageText);
        Assert.Equal(Visibility.Collapsed, view.ActionButton.Visibility);
    });

    [Fact]
    public void 一覧を渡さず案内があれば出す_ボタンの名前があればボタンも() => Sta.Run(() =>
    {
        var view = new EmptyListHintView { Hint = WithButton };
        Assert.True(view.IsShowing);
        Assert.Equal("空です", view.MessageText);
        Assert.Equal(Visibility.Visible, view.ActionButton.Visibility);
        Assert.Equal("追加", view.ActionButton.Content);

        view.Hint = TextOnly;
        Assert.True(view.IsShowing);
        Assert.Equal(Visibility.Collapsed, view.ActionButton.Visibility);

        view.Hint = null;
        Assert.False(view.IsShowing);
    });

    [Fact]
    public void 一覧が増減すると出したり消したりする() => Sta.Run(() =>
    {
        var items = new ObservableCollection<string>();
        var view = new EmptyListHintView { Items = items, Hint = WithButton };
        Assert.True(view.IsShowing);

        items.Add("a");
        Assert.False(view.IsShowing);
        Assert.Equal(Visibility.Collapsed, view.ActionButton.Visibility);

        items.Clear();
        Assert.True(view.IsShowing);
    });

    [Fact]
    public void 一覧を入れ替えると前の一覧の変化は見ない() => Sta.Run(() =>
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

        view.Items = Array.Empty<string>();
        Assert.True(view.IsShowing);
        view.Items = null;
        Assert.True(view.IsShowing);
    });

    [Fact]
    public void ボタンを押すとコマンドを実行する() => Sta.Run(() =>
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
    public void 文はクリックを通す() => Sta.Run(() =>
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
