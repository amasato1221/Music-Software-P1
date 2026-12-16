using MusicSoftware.Core.DataStorage;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests.DataStorage;

/// <summary>始める前の空き容量の確認（テスト仕様書 3.10）。</summary>
public class FreeSpaceCheckTests
{
    private const long MB = FreeSpaceCheck.MB;

    /// <summary>決めた空き容量を返す調べ方（聞かれた場所を覚える）。</summary>
    internal sealed class FixedProbe : IFreeSpaceProbe
    {
        public FixedProbe(long? free) => Free = free;

        public long? Free { get; set; }

        public List<string> Paths { get; } = new();

        public long? FreeBytes(string path)
        {
            Paths.Add(path);
            return Free;
        }
    }

    /// <summary>確認の答えを決めておけるダイアログ。</summary>
    internal sealed class AnswerDialogs : IDialogService
    {
        public bool Answer { get; set; }

        public List<(string Title, string Message)> Confirms { get; } = new();

        public IReadOnlyList<string> OpenFiles(string title, string filter, bool multiselect) => Array.Empty<string>();

        public string? SaveFile(string title, string filter, string defaultFileName) => null;

        public string? PickFolder(string title) => null;

        public bool Confirm(string title, string message)
        {
            Confirms.Add((title, message));
            return Answer;
        }

        public void ShowError(string title, string message)
        {
        }
    }

    [Theory]
    [InlineData(1.0, 48000, 2, 2, 192000L)]
    [InlineData(0.5, 44100, 1, 3, 66150L)]
    [InlineData(0.00001, 48000, 2, 4, 4L)]      // 端数は切り上げ（3.84 → 4）
    [InlineData(0.0, 48000, 2, 2, 0L)]          // 長さ 0
    [InlineData(-3.0, 48000, 2, 2, 0L)]         // 負の長さ
    [InlineData(double.NaN, 48000, 2, 2, 0L)]   // 数でない
    [InlineData(1e300, 48000, 2, 4, long.MaxValue)] // 大きすぎる
    public void PcmBytes_長さと形式からバイト数を見積もる(double seconds, int rate, int channels, int bytes, long expected)
    {
        Assert.Equal(expected, FreeSpaceCheck.PcmBytes(seconds, rate, channels, bytes));
    }

    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(48000, 0, 2)]
    [InlineData(48000, 2, 0)]
    public void PcmBytes_形式が0以下なら例外(int rate, int channels, int bytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FreeSpaceCheck.PcmBytes(1, rate, channels, bytes));
    }

    [Theory]
    [InlineData(null, 100L, false)]                        // 空きが分からない → 足りるとみなす
    [InlineData(300L * MB, 100L * MB, false)]               // ちょうど 見積もり＋残す量 → 足りる
    [InlineData((300L * MB) - 1, 100L * MB, true)]          // 1 バイト足りない
    [InlineData(199L * MB, -5L, true)]                      // 見積もりが負でも 0 として残す量だけは要る
    [InlineData(200L * MB, -5L, false)]
    [InlineData(long.MaxValue - 1, long.MaxValue, true)]    // 足し算があふれたら上限に丸めて比べる
    public void IsShort_見積もりと残す量より空きが少ないとき(long? free, long required, bool expected)
    {
        Assert.Equal(expected, FreeSpaceCheck.IsShort(free, required));
    }

    [Fact]
    public void Message_使う量と空き容量と対処を書く()
    {
        string text = FreeSpaceCheck.Message("録音", 1536 * 1024, 512);

        Assert.Contains("録音に使う量（目安）：1.5 MB", text);
        Assert.Contains("空き容量：512 バイト", text);
        Assert.Contains("データと容量", text);
        Assert.EndsWith("このまま始めますか？", text);
    }

    [Fact]
    public void Message_負の値は0として書く()
    {
        string text = FreeSpaceCheck.Message("書き出し", -1, -1);

        Assert.Contains("書き出しに使う量（目安）：0 バイト", text);
        Assert.Contains("空き容量：0 バイト", text);
    }

    [Fact]
    public void ConfirmEnough_足りるときは尋ねずに進める()
    {
        var probe = new FixedProbe(10_000 * MB);
        var dialogs = new AnswerDialogs();

        Assert.True(FreeSpaceCheck.ConfirmEnough(probe, dialogs, "録音", "録音", "/rec", 100 * MB));
        Assert.Empty(dialogs.Confirms);
        Assert.Equal(new[] { "/rec" }, probe.Paths);
    }

    [Fact]
    public void ConfirmEnough_分からないときは尋ねずに進める()
    {
        var dialogs = new AnswerDialogs();

        Assert.True(FreeSpaceCheck.ConfirmEnough(new FixedProbe(null), dialogs, "録音", "録音", "/rec", 100 * MB));
        Assert.Empty(dialogs.Confirms);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConfirmEnough_足りないおそれがあれば尋ねて答えに従う(bool answer)
    {
        var dialogs = new AnswerDialogs { Answer = answer };

        Assert.Equal(answer, FreeSpaceCheck.ConfirmEnough(new FixedProbe(50 * MB), dialogs, "パート分離", "パート分離", "/stems", 100 * MB));
        (string title, string message) = Assert.Single(dialogs.Confirms);
        Assert.Equal("パート分離", title);
        Assert.Contains("空き容量：50.0 MB", message);
    }

    [Fact]
    public void ConfirmEnough_調べ方やダイアログが無ければ例外()
    {
        Assert.Throws<ArgumentNullException>(() => FreeSpaceCheck.ConfirmEnough(null!, new AnswerDialogs(), "t", "w", "/", 1));
        Assert.Throws<ArgumentNullException>(() => FreeSpaceCheck.ConfirmEnough(new FixedProbe(1), null!, "t", "w", "/", 1));
    }

    [Theory]
    [InlineData(1L, 2L, 3L)]
    [InlineData(long.MaxValue - 1, 1L, long.MaxValue)]
    [InlineData(long.MaxValue, 1L, long.MaxValue)]
    public void SafeAdd_あふれたら上限にする(long a, long b, long expected)
    {
        Assert.Equal(expected, FreeSpaceCheck.SafeAdd(a, b));
    }

    [Fact]
    public void DriveFreeSpaceProbe_本物のドライブの空き容量を返す()
    {
        string temp = Path.GetTempPath();

        Assert.Equal(DriveFreeSpace.Of(temp).HasValue, DriveFreeSpaceProbe.Instance.FreeBytes(temp).HasValue);
        Assert.Null(DriveFreeSpaceProbe.Instance.FreeBytes(""));
    }
}
