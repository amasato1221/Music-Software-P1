using MusicSoftware.Core.FileOpen;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Tests.Fakes;

namespace MusicSoftware.Core.Tests.FileOpen;

/// <summary>
/// 開くモードの指定（起動引数の「--mode」、二重起動の知らせの版2、FileOpenRouter の振り分け）。DJ1 の L-04・L-05 の受け口。
/// </summary>
public sealed class LaunchModeTests
{
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "launch-mode-base");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    private static readonly Func<string, bool> AllExist = _ => true;

    private class Target(string modeId, string extension, bool result = true) : IFileOpenTarget
    {
        public List<string[]> Calls { get; } = new();

        public string ModeId { get; } = modeId;

        public bool CanOpenFile(string path) => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

        public bool OpenFiles(IReadOnlyList<string> paths)
        {
            Calls.Add(paths.ToArray());
            return result;
        }
    }

    /// <summary>指定されたときだけの開き先</summary>
    private sealed class RequestedTarget(string modeId, string extension) : Target(modeId, extension), IRequestedFileOpenTarget;

    private sealed class Navigator : IModeNavigator
    {
        public List<string> Switched { get; } = new();

        public string CurrentModeId => Switched.LastOrDefault() ?? string.Empty;

        public void SwitchTo(string modeId) => Switched.Add(modeId);
    }

    // ───────────── LaunchArguments.Parse ─────────────

    [Fact]
    public void Parse_null_なら空でモードなし()
    {
        LaunchRequest request = LaunchArguments.Parse(null);
        Assert.Empty(request.Files);
        Assert.Null(request.ModeId);
    }

    [Fact]
    public void Parse_モードの指定がなければ_null()
    {
        LaunchRequest request = LaunchArguments.Parse(["a.wav", "--veloapp-install"], Base);
        Assert.Equal([Path.Combine(Base, "a.wav")], request.Files);
        Assert.Null(request.ModeId);
    }

    [Fact]
    public void Parse_mode_と値の2つの引数_値はファイルにしない()
    {
        LaunchRequest request = LaunchArguments.Parse(["--mode", "Recorder", "ミックス.wav"], Base);
        Assert.Equal("recorder", request.ModeId);
        Assert.Equal([Path.Combine(Base, "ミックス.wav")], request.Files);
    }

    [Fact]
    public void Parse_イコールでつないだ形()
    {
        LaunchRequest request = LaunchArguments.Parse(["ミックス.wav", "--mode=\" recorder \""], Base);
        Assert.Equal("recorder", request.ModeId);
        Assert.Equal([Path.Combine(Base, "ミックス.wav")], request.Files);
    }

    [Fact]
    public void Parse_値が空のイコールは指定なし()
    {
        Assert.Null(LaunchArguments.Parse(["--mode=", "a.wav"], Base).ModeId);
    }

    [Theory]
    [InlineData(null)]                  // 最後で値がない
    [InlineData("")]                    // 値が空
    [InlineData("  ")]                  // 値が空白
    [InlineData("--veloapp-install")]   // 次がオプション
    [InlineData("-psn_0_1")]            // 次が Mac の古い起動の引数
    public void Parse_値のない_mode_は指定なしで次の引数を飲み込まない(string? next)
    {
        string?[] args = next is null ? ["--mode"] : ["--mode", next];
        LaunchRequest request = LaunchArguments.Parse(args, Base);
        Assert.Null(request.ModeId);
        Assert.Empty(request.Files);
    }

    [Fact]
    public void Parse_モードの指定が2つなら後のもの()
    {
        Assert.Equal("player", LaunchArguments.Parse(["--mode", "recorder", "--mode=player"], Base).ModeId);
    }

    [Theory]
    [InlineData("recorder", "recorder")]
    [InlineData(" Player ", "player")]
    [InlineData("\"recorder\"", "recorder")]
    [InlineData("\"\"", null)]
    [InlineData("  ", null)]
    public void NormalizeModeId_小文字にそろえ空は_null(string value, string? expected) =>
        Assert.Equal(expected, LaunchArguments.NormalizeModeId(value));

    [Fact]
    public void LaunchRequest_Empty_は何もない()
    {
        Assert.Empty(LaunchRequest.Empty.Files);
        Assert.Null(LaunchRequest.Empty.ModeId);
    }

    // ───────────── SingleInstanceMessage 版2 ─────────────

    [Fact]
    public void EncodeRequest_モードがあれば版2()
    {
        string text = SingleInstanceMessage.EncodeRequest(new LaunchRequest(["a.wav", "b\nc"], "recorder"));
        Assert.Equal("MSP1-OPEN/2\nmode=recorder\na.wav", text);
        Assert.Throws<ArgumentNullException>(() => SingleInstanceMessage.EncodeRequest(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("rec\norder")]
    [InlineData("rec\rorder")]
    public void EncodeRequest_モードがない_書けないモードは版1(string? mode)
    {
        Assert.Equal("MSP1-OPEN/1\na.wav", SingleInstanceMessage.EncodeRequest(new LaunchRequest(["a.wav"], mode)));
    }

    [Fact]
    public void DecodeRequest_版2を読む()
    {
        LaunchRequest request = SingleInstanceMessage.DecodeRequest("MSP1-OPEN/2\r\nmode=Recorder\r\na.wav\r\n\r\nb.wav")!;
        Assert.Equal("recorder", request.ModeId);
        Assert.Equal(["a.wav", "b.wav"], request.Files);

        // モードの値が空なら指定なし。ファイルなしも読める
        LaunchRequest empty = SingleInstanceMessage.DecodeRequest("MSP1-OPEN/2\nmode=")!;
        Assert.Null(empty.ModeId);
        Assert.Empty(empty.Files);
    }

    [Fact]
    public void DecodeRequest_版1はモードなし()
    {
        LaunchRequest request = SingleInstanceMessage.DecodeRequest("MSP1-OPEN/1\na.wav")!;
        Assert.Null(request.ModeId);
        Assert.Equal(["a.wav"], request.Files);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OTHER\na.wav")]
    [InlineData("MSP1-OPEN/2")]                // 2行目がない
    [InlineData("MSP1-OPEN/2\na.wav")]         // 2行目が mode= でない
    [InlineData("MSP1-OPEN/3\nmode=recorder")]  // 知らない版
    public void DecodeRequest_形式が違えば_null(string? text) => Assert.Null(SingleInstanceMessage.DecodeRequest(text));

    [Fact]
    public void DecodeRequest_長すぎれば_null()
    {
        Assert.Null(SingleInstanceMessage.DecodeRequest("MSP1-OPEN/2\nmode=r\n" + new string('x', SingleInstanceMessage.MaxLength)));
    }

    [Fact]
    public void Decode_版2でもファイルだけを返す()
    {
        Assert.Equal(["a.wav"], SingleInstanceMessage.Decode("MSP1-OPEN/2\nmode=recorder\na.wav"));
    }

    // ───────────── SingleInstanceChannel の頼みの受け渡し ─────────────

    [Fact]
    public async Task モードの指定付きで送って受け取る()
    {
        string name = "MSP1Test-" + Guid.NewGuid().ToString("N")[..12];
        using SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(name)!;
        var received = new System.Collections.Concurrent.BlockingCollection<LaunchRequest>();
        channel.StartListeningForRequests(received.Add);

        LaunchRequest got = await SendUntilReceivedAsync(name, new LaunchRequest(["mix.wav"], "recorder"), received);

        Assert.Equal("recorder", got.ModeId);
        Assert.Equal(["mix.wav"], got.Files);
    }

    [Fact]
    public void 頼みの受け渡し_引数の確認()
    {
        Assert.Throws<ArgumentException>(() => SingleInstanceChannel.TrySendRequest("", LaunchRequest.Empty, Wait));
        Assert.Throws<ArgumentNullException>(() => SingleInstanceChannel.TrySendRequest("x", null!, Wait));
        Assert.False(SingleInstanceChannel.TrySendRequest("MSP1Test-" + Guid.NewGuid().ToString("N")[..12], LaunchRequest.Empty, TimeSpan.FromMilliseconds(100)));
        using SingleInstanceChannel channel = SingleInstanceChannel.TryCreate("MSP1Test-" + Guid.NewGuid().ToString("N")[..12])!;
        Assert.Throws<ArgumentNullException>(() => channel.StartListeningForRequests(null!));
    }

    /// <summary>届くまで送り直す（Linux の名前付きパイプは作り直しの間のつなぎが切れることがあるため）。</summary>
    private static async Task<LaunchRequest> SendUntilReceivedAsync(
        string name, LaunchRequest request, System.Collections.Concurrent.BlockingCollection<LaunchRequest> received)
    {
        for (int i = 0; i < 20; i++)
        {
            if (await Task.Run(() => SingleInstanceChannel.TrySendRequest(name, request, Wait))
                && received.TryTake(out LaunchRequest? got, TimeSpan.FromMilliseconds(500)))
            {
                return got;
            }

            await Task.Delay(SingleInstanceChannel.RetryDelay);
        }

        throw new TimeoutException("知らせが届きませんでした");
    }

    // ───────────── FileOpenRouter のモード指定 ─────────────

    [Fact]
    public void 指定なしでは指定のときだけの開き先を選ばない()
    {
        var recorder = new RequestedTarget("recorder", ".wav");
        var player = new Target("player", ".wav");
        var nav = new Navigator();

        FileOpenResult result = new FileOpenRouter([recorder, player], nav, new RecordingStatus(), AllExist).Open(["a.wav"]);

        Assert.Empty(recorder.Calls);
        Assert.Single(player.Calls);
        Assert.Equal(new FileOpenResult(1, 0, 0, "player"), result);
    }

    [Fact]
    public void 指定されたモードで開ける種類ならそのモードで開く()
    {
        var player = new Target("player", ".wav");
        var recorder = new RequestedTarget("recorder", ".wav");
        var nav = new Navigator();

        FileOpenResult result = new FileOpenRouter([player, recorder], nav, new RecordingStatus(), AllExist)
            .OpenRequest(new LaunchRequest(["a.wav"], "RECORDER"));

        Assert.Empty(player.Calls);
        Assert.Equal(["a.wav"], Assert.Single(recorder.Calls));
        Assert.Equal(["recorder"], nav.Switched);
        Assert.Equal(new FileOpenResult(1, 0, 0, "recorder"), result);
    }

    [Fact]
    public void 指定されたモードで開けない種類は指定なしと同じ振り分け()
    {
        var seq = new Target("seq", ".msproj");
        var player = new Target("player", ".wav");
        var recorder = new RequestedTarget("recorder", ".wav");
        var nav = new Navigator();

        FileOpenResult result = new FileOpenRouter([seq, player, recorder], nav, new RecordingStatus(), AllExist)
            .Open(["a.msproj", "b.wav"], "recorder");

        Assert.Equal(["a.msproj"], Assert.Single(seq.Calls));
        Assert.Equal(["b.wav"], Assert.Single(recorder.Calls));
        Assert.Empty(player.Calls);
        Assert.Equal(["seq"], nav.Switched);
        Assert.Equal(2, result.Opened);
    }

    [Fact]
    public void 知らないモードの指定は指定なしと同じ()
    {
        var player = new Target("player", ".wav");
        var recorder = new RequestedTarget("recorder", ".wav");
        var status = new RecordingStatus();

        FileOpenResult result = new FileOpenRouter([player, recorder], new Navigator(), status, AllExist).Open(["a.wav", "b.txt"], "unknown");

        Assert.Single(player.Calls);
        Assert.Empty(recorder.Calls);
        Assert.Equal(new FileOpenResult(1, 0, 1, "player"), result);
        Assert.Equal("このアプリでは開けない種類のファイルです：b.txt", Assert.Single(status.Messages));
    }

    [Fact]
    public void 普通の開き先もモードの指定で選べる()
    {
        // プレイヤーを指定すると、先に並んだ別のモードより優先する
        var first = new Target("first", ".wav");
        var player = new Target("player", ".wav");
        FileOpenResult result = new FileOpenRouter([first, player], new Navigator(), new RecordingStatus(), AllExist).Open(["a.wav"], "player");
        Assert.Empty(first.Calls);
        Assert.Single(player.Calls);
        Assert.Equal("player", result.ModeId);
    }

    [Fact]
    public void 指定のときだけの開き先しか開けない種類は_指定なしなら開けない種類()
    {
        var recorder = new RequestedTarget("recorder", ".wav");
        var status = new RecordingStatus();
        FileOpenResult result = new FileOpenRouter([recorder], new Navigator(), status, AllExist).OpenRequest(new LaunchRequest(["a.wav"], null));
        Assert.Empty(recorder.Calls);
        Assert.Equal(new FileOpenResult(0, 0, 1, null), result);
        Assert.Throws<ArgumentNullException>(() => new FileOpenRouter([recorder], new Navigator(), status).OpenRequest(null!));
    }
}
