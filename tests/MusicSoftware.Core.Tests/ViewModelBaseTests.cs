using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

public class ObservableObjectTests
{
    private sealed class Sample : ObservableObject
    {
        private int _value;

        public int Value { get => _value; set => SetProperty(ref _value, value); }

        public bool SetAndReport(int v) => SetProperty(ref _value, v, nameof(Value));
    }

    [Fact]
    public void SetProperty_値が変わる_通知してtrue()
    {
        var s = new Sample();
        var names = new List<string?>();
        s.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Assert.True(s.SetAndReport(5));
        Assert.Equal(new[] { "Value" }, names);
    }

    [Fact]
    public void SetProperty_同じ値_通知せずfalse()
    {
        var s = new Sample { Value = 5 };
        int count = 0;
        s.PropertyChanged += (_, _) => count++;
        Assert.False(s.SetAndReport(5));
        Assert.Equal(0, count);
    }

    [Fact]
    public void SetProperty_購読者なし_例外にならない()
    {
        var s = new Sample();
        s.Value = 3;
        Assert.Equal(3, s.Value);
    }
}

public class RelayCommandTests
{
    [Fact]
    public void 引数なし_実行可否なし_常に実行できる()
    {
        int count = 0;
        var c = new RelayCommand(() => count++);
        Assert.True(c.CanExecute(null));
        c.Execute(null);
        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void 引数なし_実行可否あり_可否に従う(bool can, int expected)
    {
        int count = 0;
        var c = new RelayCommand(() => count++, () => can);
        Assert.Equal(can, c.CanExecute(null));
        c.Execute(null);
        Assert.Equal(expected, count);
    }

    [Fact]
    public void 引数あり_引数が渡る()
    {
        object? received = null;
        var c = new RelayCommand(p => received = p, p => p is string);
        c.Execute(123);
        Assert.Null(received);
        c.Execute("abc");
        Assert.Equal("abc", received);
    }

    [Fact]
    public void 引数なし_処理がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RelayCommand((Action)null!));
    }

    [Fact]
    public void 引数あり_処理がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new RelayCommand((Action<object?>)null!, null));
    }

    [Fact]
    public void RaiseCanExecuteChanged_購読者あり_通知される()
    {
        var c = new RelayCommand(() => { });
        int count = 0;
        c.CanExecuteChanged += (_, _) => count++;
        c.RaiseCanExecuteChanged();
        Assert.Equal(1, count);
    }

    [Fact]
    public void RaiseCanExecuteChanged_購読者なし_例外にならない()
    {
        new RelayCommand(() => { }).RaiseCanExecuteChanged();
    }
}
