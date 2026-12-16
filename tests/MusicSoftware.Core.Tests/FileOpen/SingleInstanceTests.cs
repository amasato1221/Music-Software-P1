using System.IO.Pipes;
using System.Text;
using MusicSoftware.Core.FileOpen;

namespace MusicSoftware.Core.Tests.FileOpen;

/// <summary>二重起動のときのファイルの受け渡し（SingleInstanceMessage・SingleInstanceChannel）。</summary>
public sealed class SingleInstanceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private static string UniqueName() => "MSP1Test-" + Guid.NewGuid().ToString("N")[..12];

    [Fact]
    public void Encode_空や改行を含むものは除いて見出しを付ける()
    {
        string text = SingleInstanceMessage.Encode(["a.msproj", "", " ", "b\nc", "d\re", @"C:\曲\x.wav"]);
        Assert.Equal("MSP1-OPEN/1\na.msproj\nC:\\曲\\x.wav", text);
        Assert.Equal("MSP1-OPEN/1", SingleInstanceMessage.Encode([]));
        Assert.Throws<ArgumentNullException>(() => SingleInstanceMessage.Encode(null!));
    }

    [Fact]
    public void Encode_Decode_数の上限で切る()
    {
        string[] many = Enumerable.Range(0, SingleInstanceMessage.MaxFiles + 5).Select(i => $"{i}.wav").ToArray();
        Assert.Equal(SingleInstanceMessage.MaxFiles, SingleInstanceMessage.Decode(SingleInstanceMessage.Encode(many))!.Count);
        string raw = SingleInstanceMessage.Header + "\n" + string.Join('\n', many);
        Assert.Equal(SingleInstanceMessage.MaxFiles, SingleInstanceMessage.Decode(raw)!.Count);
    }

    [Fact]
    public void Decode_形式が違えば_null()
    {
        Assert.Null(SingleInstanceMessage.Decode(null));
        Assert.Null(SingleInstanceMessage.Decode(""));
        Assert.Null(SingleInstanceMessage.Decode("OTHER\na.wav"));
        Assert.Null(SingleInstanceMessage.Decode(SingleInstanceMessage.Header + new string('x', SingleInstanceMessage.MaxLength)));
    }

    [Fact]
    public void Decode_CRLF_空行を許す()
    {
        Assert.Equal(["a.wav", "b.wav"], SingleInstanceMessage.Decode("MSP1-OPEN/1\r\na.wav\r\n\r\nb.wav\r\n"));
        Assert.Empty(SingleInstanceMessage.Decode("MSP1-OPEN/1")!);
    }

    [Fact]
    public void NameFor_置き場所とユーザーごとに決まる()
    {
        string a = SingleInstanceChannel.NameFor(@"C:\Users\u\AppData\Local\MusicSoftwareP1\current\", "u");
        Assert.Equal(a, SingleInstanceChannel.NameFor(@"c:\users\U\AppData\Local\MusicSoftwareP1\current", "U"));
        Assert.NotEqual(a, SingleInstanceChannel.NameFor(@"C:\other", "u"));
        Assert.NotEqual(a, SingleInstanceChannel.NameFor(@"C:\Users\u\AppData\Local\MusicSoftwareP1\current", "v"));
        Assert.StartsWith("MusicSoftwareP1-", a);
        Assert.Equal("MusicSoftwareP1-".Length + 16, a.Length);
        Assert.Throws<ArgumentNullException>(() => SingleInstanceChannel.NameFor(null!, "u"));
        Assert.Throws<ArgumentNullException>(() => SingleInstanceChannel.NameFor("a", null!));
    }

    [Fact]
    public void 最初の起動だけが待ち受け役になる()
    {
        string name = UniqueName();
        using (SingleInstanceChannel? first = SingleInstanceChannel.TryCreate(name))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstanceChannel.TryCreate(name));
        }

        // 閉じたら次の起動が待ち受け役になれる
        using SingleInstanceChannel? again = SingleInstanceChannel.TryCreate(name);
        Assert.NotNull(again);
        Assert.Throws<ArgumentException>(() => SingleInstanceChannel.TryCreate(""));
    }

    [Fact]
    public void 待ち受けがなければ送れない()
    {
        Assert.False(SingleInstanceChannel.TrySend(UniqueName(), ["a.wav"], TimeSpan.FromMilliseconds(100)));
        Assert.Throws<ArgumentException>(() => SingleInstanceChannel.TrySend("", [], Wait));
        Assert.Throws<ArgumentNullException>(() => SingleInstanceChannel.TrySend("x", null!, Wait));
    }

    [Fact]
    public async Task 送ったファイルを順に受け取る()
    {
        string name = UniqueName();
        using SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(name)!;
        var received = new System.Collections.Concurrent.BlockingCollection<IReadOnlyList<string>>();
        channel.StartListening(received.Add);

        Assert.Equal(["a.msproj", "b.wav"], await SendUntilReceivedAsync(name, ["a.msproj", "b.wav"], received));

        // ファイルなし（前に出すだけ）も受け取れる。続けて何度でも受け取る
        Assert.Empty(await SendUntilReceivedAsync(name, [], received));
    }

    [Fact]
    public async Task 形式の違う知らせは捨てて待ち続ける()
    {
        string name = UniqueName();
        using SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(name)!;
        var received = new System.Collections.Concurrent.BlockingCollection<IReadOnlyList<string>>();
        channel.StartListening(received.Add);

        await SendRawAsync(name, Encoding.UTF8.GetBytes("OTHER\nx.wav"));

        Assert.Equal(["ok.wav"], await SendUntilReceivedAsync(name, ["ok.wav"], received));
    }

    [Fact]
    public void 待ち受けは1回だけ_閉じたあとは始められない()
    {
        SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(UniqueName())!;
        Assert.Throws<ArgumentNullException>(() => channel.StartListening(null!));
        channel.StartListening(_ => { });
        Assert.Throws<InvalidOperationException>(() => channel.StartListening(_ => { }));
        channel.Dispose();
        channel.Dispose();
        Assert.Throws<ObjectDisposedException>(() => channel.StartListening(_ => { }));
    }

    [Fact]
    public void 待ち受けを始めずに閉じてもよい()
    {
        SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(UniqueName())!;
        channel.Dispose();
    }

    [Fact]
    public async Task ReadLimitedAsync_上限を超えたら空にする()
    {
        byte[] ok = Encoding.UTF8.GetBytes("MSP1-OPEN/1\n曲.msproj");
        Assert.Equal("MSP1-OPEN/1\n曲.msproj", await SingleInstanceChannel.ReadLimitedAsync(new MemoryStream(ok), CancellationToken.None));
        var big = new MemoryStream(new byte[(SingleInstanceMessage.MaxLength * 4) + 1]);
        Assert.Equal(string.Empty, await SingleInstanceChannel.ReadLimitedAsync(big, CancellationToken.None));
    }

    [Fact]
    public async Task 同じ名前のパイプが使われていても空くまで待ち受けを続ける()
    {
        string name = UniqueName();
        using SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(name)!;
        var received = new System.Collections.Concurrent.BlockingCollection<IReadOnlyList<string>>();
        var occupying = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        channel.StartListening(received.Add);
        await Task.Delay(SingleInstanceChannel.RetryDelay * 2);
        await occupying.DisposeAsync();

        Assert.Equal(["a.wav"], await SendUntilReceivedAsync(name, ["a.wav"], received));
    }

    [Fact]
    public async Task 失敗のあと待っている間に閉じても止まる()
    {
        string name = UniqueName();
        SingleInstanceChannel channel = SingleInstanceChannel.TryCreate(name)!;
        await using var occupying = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        channel.StartListening(_ => { });
        await Task.Delay(50);
        channel.Dispose();
    }

    /// <summary>
    /// 届くまで送り直して、届いたファイルを返す。Linux の名前付きパイプ（Unix ドメインソケット）は、前の知らせを読み終えて
    /// 次の待ち受けを作り直す間に来たつなぎを切ることがあるため（Windows では起きない）。
    /// </summary>
    private static async Task<IReadOnlyList<string>> SendUntilReceivedAsync(
        string name, IReadOnlyList<string> files, System.Collections.Concurrent.BlockingCollection<IReadOnlyList<string>> received)
    {
        for (int i = 0; i < 20; i++)
        {
            if (await Task.Run(() => SingleInstanceChannel.TrySend(name, files, Wait))
                && received.TryTake(out IReadOnlyList<string>? got, TimeSpan.FromMilliseconds(500)))
            {
                return got;
            }

            await Task.Delay(SingleInstanceChannel.RetryDelay);
        }

        throw new TimeoutException("知らせが届きませんでした");
    }

    private static async Task SendRawAsync(string name, byte[] data)
    {
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(5000);
        await client.WriteAsync(data);
    }
}
