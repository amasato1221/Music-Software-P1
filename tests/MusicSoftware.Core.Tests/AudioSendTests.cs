using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests;

/// <summary>モード間の音声の送り先（AudioSendService、Issue #114）。</summary>
public class AudioSendServiceTests
{
    private sealed class Navigator : IModeNavigator
    {
        public List<string> Switched { get; } = new();

        public string CurrentModeId => "recorder";

        public void SwitchTo(string modeId) => Switched.Add(modeId);
    }

    /// <summary>音声だけを受け取る送り先（result で成功・失敗を決める）。</summary>
    private sealed class Target(string id, string label, bool result = true) : IAssetLoadTarget
    {
        public List<AssetReference> Loaded { get; } = new();

        public string ModeId => id;

        public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? label : null;

        public bool LoadAsset(AssetReference asset)
        {
            Loaded.Add(asset);
            return result;
        }
    }

    /// <summary>音声を受け取らない送り先（シンセのプリセットなど）。</summary>
    private sealed class PresetOnlyTarget : IAssetLoadTarget
    {
        public string ModeId => "synth";

        public string? GetLoadLabel(AssetKind kind) => kind == AssetKind.SynthPreset ? "シンセで使う" : null;

        public bool LoadAsset(AssetReference asset) => true;
    }

    private readonly Navigator _navigator = new();
    private readonly Target _player = new("player", "プレイヤーで再生");
    private readonly Target _sampler = new("sampler", "サンプラーのパッドへ");

    private AudioSendService Connected()
    {
        var router = new AssetLoadRouter(_navigator);
        router.Register(_player);
        router.Register(new PresetOnlyTarget());
        router.Register(_sampler);
        return new AudioSendService { Router = router };
    }

    [Fact]
    public void つながる前は送り先なしで送れない()
    {
        var service = new AudioSendService();
        Assert.False(service.IsConnected);
        Assert.Empty(service.GetActions(null));
        Assert.False(service.Send(new AssetLoadAction(_player, "x"), "a.wav"));
        Assert.Empty(_player.Loaded);
    }

    [Fact]
    public void 音声を受け取る送り先だけを登録順に返す()
    {
        AudioSendService service = Connected();
        Assert.True(service.IsConnected);
        Assert.Equal(new[] { "プレイヤーで再生", "サンプラーのパッドへ" }, service.GetActions(null).Select(a => a.Label));
    }

    [Theory]
    [InlineData("player", new[] { "サンプラーのパッドへ" })]          // 自分を除く
    [InlineData("recorder", new[] { "プレイヤーで再生", "サンプラーのパッドへ" })] // 送り先にない ID は何も除かない
    public void 送る側の自分は除く(string exclude, string[] expected) =>
        Assert.Equal(expected, Connected().GetActions(exclude).Select(a => a.Label));

    [Fact]
    public void 送ると長い音声の素材として渡し_送り先のモードへ切り替える()
    {
        AudioSendService service = Connected();
        AssetLoadAction action = service.GetActions(null)[1];
        Assert.True(service.Send(action, Path.Combine("dir", "take 1.wav")));
        AssetReference sent = Assert.Single(_sampler.Loaded);
        Assert.Equal(AssetKind.LongAudio, sent.Kind);
        Assert.Equal("take 1", sent.Name);
        Assert.Equal(Path.Combine("dir", "take 1.wav"), sent.FilePath);
        Assert.Null(sent.PreviewPreset);
        Assert.Equal(new[] { "sampler" }, _navigator.Switched);
    }

    [Fact]
    public void 送り先が失敗したら切り替えずに_false()
    {
        var failing = new Target("audioedit", "オーディオ編集で開く", result: false);
        var router = new AssetLoadRouter(_navigator);
        router.Register(failing);
        var service = new AudioSendService { Router = router };
        Assert.False(service.Send(service.GetActions(null)[0], "a.wav"));
        Assert.Single(failing.Loaded);
        Assert.Empty(_navigator.Switched);
    }

    [Fact]
    public void 引数の確認()
    {
        AudioSendService service = Connected();
        Assert.Throws<ArgumentNullException>(() => service.Send(null!, "a.wav"));
        Assert.Throws<ArgumentNullException>(() => service.Send(service.GetActions(null)[0], null!));
        Assert.Throws<ArgumentException>(() => service.Send(service.GetActions(null)[0], ""));
        Assert.Throws<ArgumentException>(() => AudioSendService.ToAsset(""));
        Assert.Throws<ArgumentNullException>(() => service.CreateMenu(null, null!));
    }

    [Fact]
    public void メニュー_送り先がなければ選べない項目を1つだけ出す()
    {
        IReadOnlyList<AudioSendMenuItem> menu = new AudioSendService().CreateMenu(null, () => "a.wav");
        AudioSendMenuItem item = Assert.Single(menu);
        Assert.Equal(AudioSendService.NoTargetLabel, item.Label);
        Assert.False(item.Command.CanExecute(null));
        item.Command.Execute(null); // 押せないので何も起きない
        Assert.Empty(_navigator.Switched);
    }

    [Theory]
    [InlineData(null, false)]   // 選んでいない
    [InlineData("", false)]     // 空
    [InlineData("a.wav", true)] // 選んでいる
    public void メニュー_ファイルを選んでいるときだけ選べる(string? path, bool canExecute)
    {
        IReadOnlyList<AudioSendMenuItem> menu = Connected().CreateMenu("player", () => path);
        AudioSendMenuItem item = Assert.Single(menu);
        Assert.Equal("サンプラーのパッドへ", item.Label);
        Assert.Equal(canExecute, item.Command.CanExecute(null));
    }

    [Fact]
    public void メニュー_選ぶと直前の処理のあとで送る_送る時点のファイルを使う()
    {
        string? path = "first.wav";
        var order = new List<string>();
        IReadOnlyList<AudioSendMenuItem> menu = Connected().CreateMenu(null, () => path, () => order.Add("before:" + _player.Loaded.Count));
        path = "second.wav";
        menu[0].Command.Execute(null);
        Assert.Equal(new[] { "before:0" }, order);
        Assert.Equal("second.wav", Assert.Single(_player.Loaded).FilePath);
        Assert.Equal(new[] { "player" }, _navigator.Switched);
    }

    [Fact]
    public void メニュー_直前の処理で送るファイルが変わったら_変わったあとのファイルを送る()
    {
        // シンセで録音中に送る場合：直前の処理（録音を止めて保存）で送るファイルが新しい録音になる
        string? path = "old.wav";
        IReadOnlyList<AudioSendMenuItem> menu = Connected().CreateMenu(null, () => path, () => path = "new.wav");
        menu[0].Command.Execute(null);
        Assert.Equal("new.wav", Assert.Single(_player.Loaded).FilePath);
        Assert.Equal(new[] { "player" }, _navigator.Switched);
    }

    [Fact]
    public void メニュー_直前の処理のあとでファイルがなくなったら送らない()
    {
        string? path = "a.wav";
        var before = 0;
        IReadOnlyList<AudioSendMenuItem> menu = Connected().CreateMenu(null, () => path, () => { before++; path = null; });
        ((Core.ViewModels.RelayCommand)menu[0].Command).Execute(null);
        Assert.Equal(1, before);
        Assert.Empty(_player.Loaded);
        Assert.Empty(_navigator.Switched);
    }

    [Fact]
    public void メニュー_直前の処理なしでも送れる()
    {
        Connected().CreateMenu(null, () => "a.wav")[1].Command.Execute(null);
        Assert.Single(_sampler.Loaded);
    }

    [Fact]
    public void メニュー_作ったあとで選択が外れたら送らない()
    {
        // 押せる判定のあとでファイルが消える場合（2回目の getPath が null）も送らない
        int calls = 0;
        IReadOnlyList<AudioSendMenuItem> menu = Connected().CreateMenu(null, () => calls++ == 0 ? "a.wav" : null, () => throw new InvalidOperationException());
        ((Core.ViewModels.RelayCommand)menu[0].Command).Execute(null);
        Assert.Empty(_player.Loaded);
        Assert.Empty(_navigator.Switched);
    }
}

/// <summary>画面へ落とされた音声ファイルの受け渡し（AudioFileDrop、Issue #114）。</summary>
public class AudioFileDropTests
{
    private sealed class ImportTarget : IAudioImportTarget
    {
        public List<IReadOnlyList<string>> Calls { get; } = new();

        public void ImportAudioFiles(IReadOnlyList<string> filePaths) => Calls.Add(filePaths);
    }

    private sealed class Status : IStatusReporter
    {
        public List<string> Messages { get; } = new();

        public void Report(string message) => Messages.Add(message);
    }

    [Theory]
    [InlineData("a.wav", true)]
    [InlineData("a.MP3", true)]      // 大文字も同じ
    [InlineData("a.flac", true)]
    [InlineData("a.aac", true)]
    [InlineData("a.m4a", true)]
    [InlineData("a.wma", true)]
    [InlineData("a.aif", true)]
    [InlineData("a.aiff", true)]
    [InlineData("a.mid", false)]     // 音声でない
    [InlineData("folder", false)]    // 拡張子なし（フォルダなど）
    [InlineData("", false)]          // 空
    [InlineData("   ", false)]       // 空白だけ
    [InlineData(null, false)]        // なし
    public void IsAudioFile(string? path, bool expected) => Assert.Equal(expected, AudioFileDrop.IsAudioFile(path));

    [Fact]
    public void 音声だけを落とした順に重なりなく取り出す()
    {
        IReadOnlyList<string> files = AudioFileDrop.SelectAudioFiles(new[] { "b.wav", "x.txt", null, "a.mp3", "B.WAV" });
        Assert.Equal(new[] { "b.wav", "a.mp3" }, files);
    }

    [Fact]
    public void 何も落とされなければ空()
    {
        Assert.Empty(AudioFileDrop.SelectAudioFiles(null));
        Assert.Empty(AudioFileDrop.SelectAudioFiles(Array.Empty<string>()));
    }

    [Fact]
    public void 音声があれば受け取り先へ渡して_true()
    {
        var target = new ImportTarget();
        var status = new Status();
        Assert.True(AudioFileDrop.Deliver(target, new[] { "memo.txt", "a.wav" }, status));
        Assert.Equal(new[] { "a.wav" }, Assert.Single(target.Calls));
        Assert.Empty(status.Messages);
    }

    [Fact]
    public void 音声がなければメッセージを出して渡さない()
    {
        var target = new ImportTarget();
        var status = new Status();
        Assert.False(AudioFileDrop.Deliver(target, new[] { "memo.txt" }, status));
        Assert.False(AudioFileDrop.Deliver(target, null, status));
        Assert.Empty(target.Calls);
        Assert.Equal(new[] { AudioFileDrop.NoAudioMessage, AudioFileDrop.NoAudioMessage }, status.Messages);
    }

    [Fact]
    public void 引数の確認()
    {
        Assert.Throws<ArgumentNullException>(() => AudioFileDrop.Deliver(null!, Array.Empty<string>(), new Status()));
        Assert.Throws<ArgumentNullException>(() => AudioFileDrop.Deliver(new ImportTarget(), Array.Empty<string>(), null!));
    }
}
