using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Tests.Fakes;
using MusicSoftware.AudioEdit.ViewModels;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.AudioEdit.Tests;

/// <summary>AudioEditMode（入口）と AudioEditModeModule（モード本体）、準備中ページのテスト。</summary>
public sealed class AudioEditModeTests
{
    private readonly FakeServices _s = new();

    [Fact]
    public void 入口_IDと名前と並び順_標準のページ()
    {
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext());
        Assert.Equal("audioedit", m.Id);
        Assert.Equal("オーディオ編集", m.DisplayName);
        Assert.Equal(AudioEditMode.Description, m.Description);
        Assert.Equal(60, m.Order);
        Assert.True(m.IsAvailable);
        Assert.Same(m.AudioEditViewModel, m.ViewModel);
        Assert.Equal(new[] { "タイミング", "音程", "切り貼り" }, m.AudioEditViewModel.Pages.Select(p => p.Title));
        Assert.Throws<ArgumentNullException>(() => AudioEditMode.Create(null!));
    }

    [Fact]
    public void 入口_読み込みとページを渡せる()
    {
        var page = new FakePage();
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), new FakeDecoder(), new IAudioEditPage[] { page });
        Assert.Same(page, m.AudioEditViewModel.SelectedPage);
    }

    [Fact]
    public void 本体_引数がnullなら例外()
    {
        var pages = AudioEditMode.CreateDefaultPages(_s.Status);
        Assert.Throws<ArgumentNullException>(() => new AudioEditModeModule(null!, new FakeDecoder(), pages));
        Assert.Throws<ArgumentNullException>(() => new AudioEditModeModule(_s.CreateContext(), null!, pages));
        Assert.Throws<ArgumentNullException>(() => new AudioEditModeModule(_s.CreateContext(), new FakeDecoder(), null!));
    }

    [Fact]
    public void 再生器を共通ミキサーへつなぎ_破棄で外す_二重破棄は何もしない()
    {
        var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext());
        Assert.Same(m.Player, Assert.Single(_s.AudioOutput.Sources));
        m.Dispose();
        Assert.Empty(_s.AudioOutput.Sources);
        m.Dispose();
        Assert.Equal(1, _s.AudioOutput.Removed);
    }

    [Fact]
    public async Task 試聴_出力先のスピーカーがなければメッセージを出して鳴らさない()
    {
        _s.AudioOutput.IsDeviceOpen = false;
        var decoder = new FakeDecoder();
        decoder.Clips["a.wav"] = TestClips.Constant(4800, 0.5f);
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), decoder, AudioEditMode.CreateDefaultPages(_s.Status));
        await m.AudioEditViewModel.OpenFileAsync("a.wav");

        m.AudioEditViewModel.PlayOriginal();

        Assert.False(m.AudioEditViewModel.IsPlaying);
        Assert.Equal(MusicSoftware.Audio.Modes.OutputDeviceCheck.Message, Assert.Single(_s.Dialogs.Errors));
    }

    [Fact]
    public void 出力につなげなくても使える()
    {
        _s.AudioOutput.Fail = true;
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext());
        Assert.Contains("オーディオ編集の音を出力へつなげませんでした", _s.Status.Messages);
        Assert.Contains(_s.Logger.Messages, x => x.StartsWith("E:", StringComparison.Ordinal));
        m.Dispose();
    }

    [Fact]
    public async Task 切替で試聴を止め_キーと終了確認と保存は画面へ任せる()
    {
        var decoder = new FakeDecoder();
        decoder.Clips["a.wav"] = TestClips.Constant(1000, 0.5f);
        var page = new FakePage();
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), decoder, new IAudioEditPage[] { page });
        AudioEditViewModel vm = m.AudioEditViewModel;
        await vm.OpenFileAsync("a.wav");
        m.OnActivated();
        Assert.True(m.HandleKey(new KeyInput("Space", true, false, false, false, false)));
        Assert.True(vm.IsPlaying);
        m.OnDeactivated();
        Assert.False(vm.IsPlaying);

        Assert.True(await m.CanCloseAsync());
        Assert.Null(((IUnsavedChangesMode)m).UnsavedName);
        page.HasPendingEdits = true;
        Assert.False(await m.CanCloseAsync());
        Assert.Equal("a.wav", m.UnsavedName);
        Assert.False(await m.SaveChangesAsync()); // 保存先を選ばなかった
        m.SaveState();
        Assert.Empty(_s.Settings.Values);
    }

    [Fact]
    public void 準備中ページは音をそのまま通す()
    {
        var page = new PlaceholderEditPage("T", "説明");
        Assert.Equal("T", page.Title);
        Assert.Equal("説明", page.Message);
        Assert.False(page.HasPendingEdits);
        AudioClip clip = AudioClip.Silence(3);
        page.Load(clip);
        page.Load(null);
        Assert.Same(clip, page.CreateRenderer()(clip));
        Assert.Same(clip, page.CreateRenderer()(clip));
        Assert.Throws<ArgumentNullException>(() => new PlaceholderEditPage(null!, "x"));
        Assert.Throws<ArgumentNullException>(() => new PlaceholderEditPage("x", null!));
    }

    [Fact]
    public async Task 音を出すモード_試聴中を知らせ_止めると止まる()
    {
        var decoder = new FakeDecoder();
        decoder.Clips["a.wav"] = TestClips.Constant(1000, 0.5f);
        using var m = (AudioEditModeModule)AudioEditMode.Create(_s.CreateContext(), decoder, new IAudioEditPage[] { new FakePage() });
        ISoundSourceMode source = m;
        int changed = 0;
        source.SoundingChanged += (_, _) => changed++;
        await m.AudioEditViewModel.OpenFileAsync("a.wav");
        int afterOpen = changed;   // 開いただけでは鳴らない

        Assert.False(source.IsSounding);
        m.AudioEditViewModel.PlayOriginal();
        Assert.True(source.IsSounding);
        Assert.Equal(afterOpen + 1, changed);

        source.StopSound();
        Assert.False(source.IsSounding);
        Assert.Equal(afterOpen + 2, changed);

        source.StopSound();   // 鳴っていなくても失敗しない
        Assert.Equal(afterOpen + 2, changed);
    }
}
