using MusicSoftware.Core.Platform;
using MusicSoftware.Player.Download;

namespace MusicSoftware.Player.Tests.Download;

/// <summary>YouTube 取り込みの計算部分のテスト（詳細設計書 4.6、テスト仕様書 3.9）。</summary>
public class DownloadLogicTests
{
    private const string Id = YouTubeFixture.VideoId;

    // ───────────── YouTubeUrl ─────────────

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("http://youtube.com/watch?v=dQw4w9WgXcQ&list=PL123&t=10")]            // http・list と t は捨てる
    [InlineData("https://m.youtube.com/watch?feature=share&v=dQw4w9WgXcQ")]           // v が2つ目
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://WWW.YouTube.com/shorts/dQw4w9WgXcQ")]                        // 大文字のホスト
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/v/dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc")]
    [InlineData("  https://www.youtu.be/dQw4w9WgXcQ  ")]                              // 前後の空白
    [InlineData("youtu.be/dQw4w9WgXcQ")]                                              // https:// の省略
    [InlineData("https://www.youtube.com/watch?x=1&=2&novalue&v=dQw4w9WgXc%51")]      // = のない組・空の名前・エスケープ
    public void リンク_読める(string text)
    {
        Assert.True(YouTubeUrl.TryNormalize(text, out string id, out string url));
        Assert.Equal(Id, id);
        Assert.Equal(YouTubeFixture.VideoUrl, url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://youtube.com/watch?v=dQw4w9WgXcQ")]          // http/https 以外
    [InlineData("https://[bad")]                                    // URL として読めない
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]        // 別のサイト
    [InlineData("https://youtu.be/")]                               // youtu.be で ID なし
    [InlineData("https://youtu.be/dQw4w9WgXcQ/extra")]             // youtu.be で区切りが多い
    [InlineData("https://www.youtube.com/watch")]                   // v なし
    [InlineData("https://www.youtube.com/watch?v=short")]           // ID の形が違う
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXc!")]     // 使えない文字
    [InlineData("https://www.youtube.com/playlist?list=PL123")]     // 再生リスト
    [InlineData("https://www.youtube.com/channel/UC1234567890")]    // 区切り2つだが動画の区分でない
    [InlineData("https://www.youtube.com/watch/dQw4w9WgXcQ")]       // watch の後ろに ID
    [InlineData("https://www.youtube.com/")]                        // パスなし
    public void リンク_読めない(string? text)
    {
        Assert.False(YouTubeUrl.TryNormalize(text, out string id, out string url));
        Assert.Equal(string.Empty, id);
        Assert.Equal(string.Empty, url);
    }

    // ───────────── DownloadFormat ─────────────

    [Fact]
    public void 形式_表示名と音声かどうか()
    {
        Assert.Equal([DownloadFormat.AudioM4a, DownloadFormat.AudioMp3, DownloadFormat.VideoMp4], DownloadFormats.All);
        Assert.True(DownloadFormat.AudioM4a.IsAudio());
        Assert.True(DownloadFormat.AudioMp3.IsAudio());
        Assert.False(DownloadFormat.VideoMp4.IsAudio());
        Assert.Equal("音声（M4A）", DownloadFormat.AudioM4a.DisplayName());
        Assert.Equal("音声（MP3）", DownloadFormat.AudioMp3.DisplayName());
        Assert.Equal("動画（MP4）", DownloadFormat.VideoMp4.DisplayName());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((DownloadFormat)99).DisplayName());
    }

    /// <summary>OS ごとの形式の選択肢（判定「Mac か」の真・偽。偽は Windows とそれ以外）。</summary>
    [Fact]
    public void 形式の選択肢_MacはMP3なし_それ以外は全部()
    {
        Assert.Equal([DownloadFormat.AudioM4a, DownloadFormat.VideoMp4], DownloadFormats.ChoicesFor(OsKind.MacOS));
        Assert.Same(DownloadFormats.All, DownloadFormats.ChoicesFor(OsKind.Windows));
        Assert.Same(DownloadFormats.All, DownloadFormats.ChoicesFor(OsKind.Other));
    }

    // ───────────── YouTubeToolPaths ─────────────

    [Fact]
    public void ツールの場所_アプリとデータのフォルダから決める()
    {
        YouTubeToolPaths p = YouTubeToolPaths.FromFolders("A", "D");
        Assert.Equal(Path.Combine("A", "tools", "yt-dlp", "yt-dlp.exe"), p.BundledYtDlp);
        Assert.Equal(Path.Combine("A", "tools", "ffmpeg"), p.FfmpegFolder);
        Assert.Equal(Path.Combine("A", "tools", "ffmpeg", "ffmpeg.exe"), p.FfmpegExe);
        Assert.Equal(Path.Combine("A", "tools", "deno", "deno.exe"), p.DenoPath);
        Assert.Equal(Path.Combine("D", "tools", "yt-dlp.exe"), p.UpdatableYtDlp);
    }

    /// <summary>
    /// OS ごとの実行ファイル名（判定「OS が Windows か」の真・偽。偽は Mac と、それ以外の両方）。
    /// </summary>
    [Theory]
    [InlineData(OsKind.Windows, ".exe")]
    [InlineData(OsKind.MacOS, "")]
    [InlineData(OsKind.Other, "")]
    public void ツールの場所_OSに合った実行ファイル名(OsKind os, string ext)
    {
        YouTubeToolPaths p = YouTubeToolPaths.FromFolders("A", "D", os);
        Assert.Equal(ext, p.ExecutableExtension);
        Assert.Equal(Path.Combine("A", "tools", "yt-dlp", "yt-dlp" + ext), p.BundledYtDlp);
        Assert.Equal(Path.Combine("A", "tools", "ffmpeg"), p.FfmpegFolder);
        Assert.Equal(Path.Combine("A", "tools", "ffmpeg", "ffmpeg" + ext), p.FfmpegExe);
        Assert.Equal(Path.Combine("A", "tools", "deno", "deno" + ext), p.DenoPath);
        Assert.Equal(Path.Combine("D", "tools", "yt-dlp" + ext), p.UpdatableYtDlp);
    }

    [Fact]
    public void ツールの場所_OSを指定しないときはWindowsと同じ()
    {
        Assert.Equal(YouTubeToolPaths.FromFolders("A", "D", OsKind.Windows), YouTubeToolPaths.FromFolders("A", "D"));
    }

    [Fact]
    public void ツールの場所_直接作るときの拡張子の既定はexe()
    {
        var p = new YouTubeToolPaths("y", "f", "d", "u");
        Assert.Equal(".exe", p.ExecutableExtension);
        Assert.Equal(Path.Combine("f", "ffmpeg.exe"), p.FfmpegExe);
    }

    // ───────────── YtDlpVersion ─────────────

    [Theory]
    [InlineData("2025.11.12", "2025.11.12", 0)]
    [InlineData("2025.12.01", "2025.11.12", 1)]      // 途中の数で決まる
    [InlineData("2025.11.12", "2026.01.01", -1)]     // 先頭の数で決まる
    [InlineData("2025.11.12.1", "2025.11.12", 1)]    // 長さが違う（足りない分は0）
    [InlineData("2025.11.12", "2025.11.12.0", 0)]
    [InlineData(" 2025.11.12 ", "2025.11.12", 0)]    // 前後の空白
    [InlineData("2025.11.12", null, 1)]              // 片方だけ読めない
    [InlineData(null, "2025.11.12", -1)]
    [InlineData("abc", "", 0)]                       // 両方読めない
    [InlineData("2025.x.1", "1", -1)]                // 数字でない区切り
    [InlineData("-1", "1", -1)]                      // 符号は認めない
    [InlineData("2025..1", "1", -1)]                 // 空の区切り
    public void 版数_比べる(string? a, string? b, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(YtDlpVersion.Compare(a, b)));
    }

    // ───────────── YtDlpCommand ─────────────

    [Theory]
    [InlineData(DownloadFormat.AudioM4a, new[] { "-f", "bestaudio[ext=m4a]/bestaudio", "-x", "--audio-format", "m4a", "--embed-metadata" })]
    [InlineData(DownloadFormat.AudioMp3, new[] { "-f", "bestaudio", "-x", "--audio-format", "mp3", "--audio-quality", "0", "--embed-metadata" })]
    [InlineData(DownloadFormat.VideoMp4, new[] { "-f", "bv*[ext=mp4]+ba[ext=m4a]/b[ext=mp4]/bv*+ba/b", "--merge-output-format", "mp4", "--embed-metadata" })]
    public void 引数_形式ごと(DownloadFormat format, string[] formatArgs)
    {
        YouTubeToolPaths tools = YouTubeToolPaths.FromFolders("A", "D");
        IReadOnlyList<string> args = YtDlpCommand.Download(YouTubeFixture.VideoUrl, format, "OUT", tools);

        Assert.Equal(["--ignore-config", "--no-playlist", "--newline"], args.Take(3));
        Assert.Equal(["--", YouTubeFixture.VideoUrl], args.TakeLast(2));
        string joined = string.Join("\n", args);
        Assert.Contains(string.Join("\n", formatArgs), joined, StringComparison.Ordinal);
        Assert.Contains($"--ffmpeg-location\n{tools.FfmpegFolder}", joined, StringComparison.Ordinal);
        Assert.Contains($"--js-runtimes\ndeno:{tools.DenoPath}", joined, StringComparison.Ordinal);
        Assert.Contains($"-o\n{Path.Combine("OUT", YtDlpCommand.OutputTemplate)}", joined, StringComparison.Ordinal);
        Assert.Contains("--print\nafter_move:MSP-FILE %(filepath)s", joined, StringComparison.Ordinal);
        Assert.Contains("download:MSP-PROGRESS %(progress.downloaded_bytes)s %(progress.total_bytes)s %(progress.total_bytes_estimate)s", args);
        Assert.Contains("postprocess:MSP-PP %(progress.postprocessor)s", args);
    }

    [Fact]
    public void 引数_不正な値は例外()
    {
        YouTubeToolPaths tools = YouTubeToolPaths.FromFolders("A", "D");
        Assert.Throws<ArgumentNullException>(() => YtDlpCommand.Download(null!, DownloadFormat.AudioM4a, "OUT", tools));
        Assert.Throws<ArgumentException>(() => YtDlpCommand.Download(" ", DownloadFormat.AudioM4a, "OUT", tools));
        Assert.Throws<ArgumentException>(() => YtDlpCommand.Download("u", DownloadFormat.AudioM4a, "", tools));
        Assert.Throws<ArgumentNullException>(() => YtDlpCommand.Download("u", DownloadFormat.AudioM4a, "OUT", null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => YtDlpCommand.Download("u", (DownloadFormat)99, "OUT", tools));
    }

    [Fact]
    public void 引数_版数と更新()
    {
        Assert.Equal(["--version"], YtDlpCommand.Version());
        Assert.Equal(["--ignore-config", "--update"], YtDlpCommand.Update());
    }

    // ───────────── YtDlpOutput ─────────────

    [Theory]
    [InlineData("MSP-PROGRESS 50 200 NA", 0.25)]          // 全体の大きさあり
    [InlineData("MSP-PROGRESS 50 NA 100.0", 0.5)]         // 見込みだけ
    [InlineData("MSP-PROGRESS 50 0 100", 0.5)]            // 全体が0なら見込みを使う
    [InlineData("  MSP-PROGRESS 300 200 NA  ", 1.0)]      // 1を超えたら1（前後の空白も許す）
    [InlineData("MSP-PROGRESS -5 200 NA", 0.0)]           // 0未満なら0
    public void 出力_進み具合(string line, double expected)
    {
        var progress = Assert.IsType<YtDlpProgressLine>(YtDlpOutput.Parse(line));
        Assert.Equal(expected, progress.Fraction!.Value, 6);
    }

    [Theory]
    [InlineData("MSP-PROGRESS NA NA NA")]                 // 何も分からない
    [InlineData("MSP-PROGRESS NA 200 NA")]                // 受信済みが分からない
    [InlineData("MSP-PROGRESS 50 NA NA")]                 // 全体が分からない
    [InlineData("MSP-PROGRESS 50 0 0")]                   // 全体も見込みも0
    [InlineData("MSP-PROGRESS 50 Infinity NA")]           // 有限でない
    [InlineData("MSP-PROGRESS 50")]                       // 値が足りない
    [InlineData("MSP-PROGRESS")]                          // 値なし
    public void 出力_進み具合が分からない(string line)
    {
        var progress = Assert.IsType<YtDlpProgressLine>(YtDlpOutput.Parse(line));
        Assert.Null(progress.Fraction);
    }

    [Fact]
    public void 出力_そのほかの行()
    {
        Assert.Equal(new YtDlpPostProcessLine("FFmpegExtractAudio"), YtDlpOutput.Parse("MSP-PP FFmpegExtractAudio"));
        Assert.Equal(new YtDlpFileLine(@"C:\曲\タイトル [x].m4a"), YtDlpOutput.Parse(@"MSP-FILE C:\曲\タイトル [x].m4a"));
        Assert.Equal(new YtDlpOtherLine("MSP-FILE"), YtDlpOutput.Parse("MSP-FILE"));                     // パスなし
        Assert.Equal(new YtDlpErrorLine("[youtube] x: Video unavailable"), YtDlpOutput.Parse("ERROR: [youtube] x: Video unavailable"));
        Assert.Equal(new YtDlpOtherLine("WARNING: something"), YtDlpOutput.Parse("WARNING: something"));
        Assert.Equal(new YtDlpOtherLine("MSP-PROGRESSX 1 2 3"), YtDlpOutput.Parse("MSP-PROGRESSX 1 2 3"));   // 印の続き
        Assert.Equal(new YtDlpOtherLine(string.Empty), YtDlpOutput.Parse(null));
    }

    // ───────────── DownloadRules ─────────────

    [Fact]
    public void 更新の時期()
    {
        var now = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        Assert.True(DownloadRules.ShouldCheckUpdate(null, now));                          // 一度も確かめていない
        Assert.True(DownloadRules.ShouldCheckUpdate(now.AddDays(-1), now));               // ちょうど1日
        Assert.True(DownloadRules.ShouldCheckUpdate(now.AddDays(-3), now));
        Assert.False(DownloadRules.ShouldCheckUpdate(now.AddHours(-23), now));            // 1日たっていない
        Assert.False(DownloadRules.ShouldCheckUpdate(now, now));
        Assert.True(DownloadRules.ShouldCheckUpdate(now.AddMinutes(1), now));             // 時計が戻された
    }

    [Theory]
    [InlineData("曲 [dQw4w9WgXcQ].m4a.part", true)]
    [InlineData("曲 [dQw4w9WgXcQ].m4a.PART", true)]
    [InlineData("曲 [dQw4w9WgXcQ].m4a.ytdl", true)]
    [InlineData("曲 [dQw4w9WgXcQ].temp.mp4.temp", true)]
    [InlineData("曲 [dQw4w9WgXcQ].f137.mp4", true)]          // 映像だけの途中ファイル
    [InlineData("曲 [dQw4w9WgXcQ].f251-drc.webm", true)]
    [InlineData("曲 [dQw4w9WgXcQ].m4a", false)]              // できあがったファイルは消さない
    [InlineData("曲 [dQw4w9WgXcQ].mp4", false)]
    [InlineData("曲 [AAAAAAAAAAA].m4a.part", false)]         // 別の動画
    [InlineData("曲 dQw4w9WgXcQ.m4a.part", false)]           // [] で囲まれていない
    [InlineData("", false)]
    public void 作りかけのファイルか(string name, bool expected)
    {
        Assert.Equal(expected, DownloadRules.IsLeftover(name, Id));
    }

    [Fact]
    public void 作りかけのファイルか_IDが空()
    {
        Assert.False(DownloadRules.IsLeftover("曲 [].m4a.part", string.Empty));
    }

    // ───────────── 失敗の報告の要約 ─────────────

    [Theory]
    [InlineData(null, "原因不明")]
    [InlineData("", "原因不明")]
    [InlineData("  ", "原因不明")]
    [InlineData("[youtube] dQw4w9WgXcQ: Video unavailable", "[youtube] （動画ID）: Video unavailable")]
    [InlineData(" Sign in\r\n2行目", "Sign in")]          // 1行目だけ（\r\n）
    [InlineData("Sign in\n2行目", "Sign in")]               // 1行目だけ（\n）
    public void 報告の要約(string? error, string expected)
    {
        Assert.Equal(expected, DownloadRules.ReportSummary(error, "dQw4w9WgXcQ"));
    }

    [Fact]
    public void 報告の要約_動画IDが空なら置き換えない()
    {
        Assert.Equal("a dQw4w9WgXcQ", DownloadRules.ReportSummary("a dQw4w9WgXcQ", string.Empty));
    }

    [Theory]
    [InlineData(DownloadRules.ReportSummaryMaxLength, DownloadRules.ReportSummaryMaxLength)]       // ちょうど上限：そのまま
    [InlineData(DownloadRules.ReportSummaryMaxLength + 1, DownloadRules.ReportSummaryMaxLength)]   // 超えたら切る
    public void 報告の要約_長さの上限(int length, int expected)
    {
        Assert.Equal(expected, DownloadRules.ReportSummary(new string('x', length), "dQw4w9WgXcQ").Length);
    }

    // ───────────── 年齢制限の判定（MCC: A=空でない、B=confirm your age、C=age-restrict） ─────────────

    [Theory]
    [InlineData(null, false)]                                                       // A偽（null）
    [InlineData("", false)]                                                         // A偽（空）
    [InlineData("[youtube] x: Video unavailable", false)]                           // A真 B偽 C偽
    [InlineData("[youtube] x: Sign in to confirm your age. This video may be inappropriate for some users.", true)] // A真 B真 C偽
    [InlineData("[youtube] x: This video is age-restricted", true)]                 // A真 B偽 C真
    [InlineData("Sign in to confirm your age (age-restricted)", true)]              // A真 B真 C真
    [InlineData("SIGN IN TO CONFIRM YOUR AGE", true)]                               // 大文字小文字を区別しない（B）
    [InlineData("AGE-RESTRICTED", true)]                                            // 大文字小文字を区別しない（C）
    [InlineData("confirm your agent", true)]                                        // 部分一致（「confirm your age」を含む）
    [InlineData("age restricted", false)]                                           // ハイフンなしは対象外
    public void 年齢制限の判定(string? error, bool expected)
    {
        Assert.Equal(expected, DownloadRules.IsAgeRestricted(error));
    }

    // FailureHintFor の条件: A=エラー文がある、B=「ffmpeg not found」を含む、C=「ffprobe not found」を含む（B・C は大文字小文字を問わない）
    [Theory]
    [InlineData(null, false)]                                                    // A偽
    [InlineData("", false)]                                                      // A真・B偽・C偽（空）
    [InlineData("ERROR: Video unavailable", false)]                              // A真・B偽・C偽
    [InlineData("Postprocessing: ffmpeg not found. Please install", true)]       // A真・B真・C偽
    [InlineData("Postprocessing: ffprobe not found. Please install", true)]      // A真・B偽・C真
    [InlineData("ffmpeg not found / ffprobe not found", true)]                   // A真・B真・C真
    [InlineData("FFMPEG NOT FOUND", true)]                                       // 大文字でも見つける
    [InlineData("FFprobe Not Found", true)]
    [InlineData("ffmpeg found", false)]                                          // 似ているが違う
    public void 失敗の案内_ffmpegを起動できないときだけウイルス対策の案内(string? error, bool blocked)
    {
        string hint = DownloadRules.FailureHintFor(error, "既定の案内");

        Assert.Equal(blocked ? DownloadRules.ToolBlockedHint : "既定の案内", hint);
    }
}
