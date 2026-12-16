using System.ComponentModel;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests.AudioTracks;

/// <summary>
/// 「ファイルの探し直し」画面（D-12）の状態と、シーケンサー画面の開く・保存・素材をまとめて保存・ファイルの探し直し（Issue #109）のテスト。
/// </summary>
public sealed class ClipRelinkTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private string Wav(string relative, double seconds = 1)
    {
        string path = Path.Combine(_dir.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return AudioTrackTestData.WriteWav(path, seconds);
    }

    private static SequencerProject ProjectWith(params AudioClipRegion[] clips)
    {
        var project = SequencerProject.CreateDefault();
        var audio = new SequencerTrack { Name = "音声", Kind = TrackKind.Audio };
        audio.Clips.AddRange(clips);
        project.Tracks.Add(audio);
        return project;
    }

    // ───────── 1行（MissingClipItem） ─────────

    [Fact]
    public void 行_表示と場所の指定()
    {
        Assert.Throws<ArgumentNullException>(() => new MissingClipItem(null!, 1, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new MissingClipItem("a", 1, null!));

        MissingClipItem? located = null;
        var item = new MissingClipItem(@"C:\元\kick.wav", 2, i => located = i);
        Assert.Equal("kick.wav", item.FileName);
        Assert.Equal(2, item.ClipCount);
        Assert.False(item.IsFound);
        Assert.Equal("見つかりません（クリップ 2 個）", item.StatusText);

        item.LocateCommand.Execute(null);
        Assert.Same(item, located);

        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        item.NewPath = "/新/kick.wav";
        Assert.True(item.IsFound);
        Assert.Equal("→ /新/kick.wav", item.StatusText);
        Assert.Equal(new[] { nameof(MissingClipItem.NewPath), nameof(MissingClipItem.IsFound), nameof(MissingClipItem.StatusText) }, changed);

        // 同じ値なら知らせない
        changed.Clear();
        item.NewPath = "/新/kick.wav";
        Assert.Empty(changed);
    }

    // ───────── 画面の状態（ClipRelinkViewModel） ─────────

    [Fact]
    public void 画面_引数と一覧()
    {
        SequencerProject project = ProjectWith(
            new AudioClipRegion(@"D:\a.wav", 0, 1),
            new AudioClipRegion(@"d:\A.wav", 480, 1),
            new AudioClipRegion(@"D:\b.wav", 0, 1));
        Assert.Throws<ArgumentNullException>(() => new ClipRelinkViewModel(null!, Array.Empty<string>(), _ => null));
        Assert.Throws<ArgumentNullException>(() => new ClipRelinkViewModel(project, null!, _ => null));
        Assert.Throws<ArgumentNullException>(() => new ClipRelinkViewModel(project, Array.Empty<string>(), null!));

        var vm = new ClipRelinkViewModel(project, new[] { @"D:\a.wav", @"D:\A.WAV", @"D:\b.wav" }, _ => null);
        Assert.Equal(2, vm.Items.Count);
        Assert.Equal(2, vm.Items[0].ClipCount);
        Assert.Equal(1, vm.Items[1].ClipCount);
        Assert.Equal(0, vm.FoundCount);
        Assert.False(vm.CanApply);
        Assert.Equal("2 個の音声ファイルが見つかりません。場所を指定すると、同じフォルダにある他のファイルも自動で探します（指定済み 0 個）。", vm.Summary);
        Assert.Throws<ArgumentNullException>(() => vm.Locate(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void 画面_選ばなければ何も変えない(string? chosen)
    {
        SequencerProject project = ProjectWith(new AudioClipRegion(@"D:\a.wav", 0, 1));
        var vm = new ClipRelinkViewModel(project, new[] { @"D:\a.wav" }, _ => chosen);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Items[0].LocateCommand.Execute(null);
        Assert.False(vm.Items[0].IsFound);
        Assert.Empty(changed);
        Assert.Equal(0, vm.Apply());
        Assert.Equal(@"D:\a.wav", project.Tracks[^1].Clips[0].FilePath);
    }

    [Fact]
    public void 画面_1つ指定すると同じフォルダの他も探す()
    {
        string a = Wav(Path.Combine("新", "a.wav"));
        string b = Wav(Path.Combine("新", "b.wav"));
        string c = Wav(Path.Combine("別", "c.wav"));
        var clipA = new AudioClipRegion(@"D:\元\a.wav", 0, 1);
        var clipB = new AudioClipRegion(@"D:\元\b.wav", 0, 1);
        var clipC = new AudioClipRegion(@"D:\元\c.wav", 0, 1);
        var clipD = new AudioClipRegion(@"D:\元\d.wav", 0, 1);
        var clipFound = new AudioClipRegion(_dir.File("ある.wav"), 0, 1);
        SequencerProject project = ProjectWith(clipA, clipB, clipC, clipD, clipFound);
        var answers = new Queue<string?>(new[] { a, c });
        var vm = new ClipRelinkViewModel(project, new[] { @"D:\元\a.wav", @"D:\元\b.wav", @"D:\元\c.wav", @"D:\元\d.wav", "" }, _ => answers.Dequeue());
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        // a を指定 → 同じフォルダの b も決まる。c（別のフォルダ）と d（どこにもない）と名前が空の行はそのまま
        vm.Items[0].LocateCommand.Execute(null);
        Assert.Equal(a, vm.Items[0].NewPath);
        Assert.Equal(b, vm.Items[1].NewPath);
        Assert.False(vm.Items[2].IsFound);
        Assert.False(vm.Items[3].IsFound);
        Assert.False(vm.Items[4].IsFound);
        Assert.Equal(2, vm.FoundCount);
        Assert.True(vm.CanApply);
        Assert.Equal(new[] { nameof(vm.FoundCount), nameof(vm.CanApply), nameof(vm.Summary) }, changed);

        // c を指定（決まっている a・b は探し直さない）
        vm.Locate(vm.Items[2]);
        Assert.Equal(c, vm.Items[2].NewPath);
        Assert.Equal(a, vm.Items[0].NewPath);

        Assert.Equal(3, vm.Apply());
        Assert.Equal(a, clipA.FilePath);
        Assert.Equal(b, clipB.FilePath);
        Assert.Equal(c, clipC.FilePath);
        Assert.Equal(@"D:\元\d.wav", clipD.FilePath);
        Assert.Equal(_dir.File("ある.wav"), clipFound.FilePath);
    }

    [Fact]
    public void 画面_フォルダのない場所を選んでも止まらない()
    {
        // ドライブの直下（親フォルダが求まらない）
        string root = Path.GetPathRoot(_dir.Path)!;
        SequencerProject project = ProjectWith(new AudioClipRegion(@"D:\a.wav", 0, 1), new AudioClipRegion(@"D:\b.wav", 0, 1));
        var vm = new ClipRelinkViewModel(project, new[] { @"D:\a.wav", @"D:\b.wav" }, _ => root, _ => true);
        vm.Locate(vm.Items[0]);
        Assert.Equal(root, vm.Items[0].NewPath);
        Assert.False(vm.Items[1].IsFound);
    }

    // ───────── シーケンサー画面：開く ─────────

    private string SaveProject(SequencerProject project, string name = "曲.msproj")
    {
        string path = _dir.File(name);
        ProjectSerializer.Save(project, path);
        return path;
    }

    private bool OpenFile(string path)
    {
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        return Vm.Open();
    }

    [Fact]
    public void 開く_別のPCの絶対パスでも同じフォルダや素材フォルダで見つける()
    {
        string same = Wav("a.wav");
        string asset = Wav(Path.Combine("曲_素材", "b.wav"), 2);
        string path = SaveProject(ProjectWith(new AudioClipRegion(@"C:\Users\他人\a.wav", 0, 0), new AudioClipRegion("/Users/他人/b.wav", 0, 0)));
        int shown = 0;
        Vm.RelinkDialogHandler = _ =>
        {
            shown++;
            return false;
        };

        Assert.True(OpenFile(path));
        List<AudioClipRegion> clips = Vm.Document.Project.Tracks[^1].Clips;
        Assert.Equal(same, clips[0].FilePath);
        Assert.Equal(asset, clips[1].FilePath);
        Assert.Equal(2, clips[1].DurationSeconds, 3);
        Assert.Equal(0, shown);
        Assert.False(Vm.Document.IsDirty);
    }

    [Fact]
    public void 開く_見つからなければ探し直し画面を出す()
    {
        string moved = Wav(Path.Combine("移動先", "lost.wav"));
        string path = SaveProject(ProjectWith(new AudioClipRegion(@"C:\元\lost.wav", 0, 0)));
        _env.Dialogs.OpenResults.Enqueue(new[] { path });
        _env.Dialogs.OpenResults.Enqueue(new[] { moved });
        ClipRelinkViewModel? shown = null;
        Vm.RelinkDialogHandler = d =>
        {
            shown = d;
            d.Locate(d.Items[0]);
            return true;
        };

        Assert.True(Vm.Open());
        Assert.NotNull(shown);
        Assert.Equal(moved, Vm.Document.Project.Tracks[^1].Clips[0].FilePath);
        Assert.Equal("1 個の音声クリップの場所を直しました。", _env.Status.Messages[^1]);
        Assert.True(Vm.Document.IsDirty);
    }

    [Fact]
    public void 開く_探し直し画面なし_キャンセル_何も指定しない()
    {
        string path = SaveProject(ProjectWith(new AudioClipRegion(@"C:\元\lost.wav", 0, 0)));

        // 画面がない（テストなど）：出さずに開く
        Assert.True(OpenFile(path));
        Assert.Contains("開きました", _env.Status.Messages[^1]);

        // キャンセル
        Vm.RelinkDialogHandler = _ => false;
        Assert.True(OpenFile(path));
        Assert.False(Vm.Document.IsDirty);

        // 反映を押したが何も指定していない
        Vm.RelinkDialogHandler = _ => true;
        Assert.True(OpenFile(path));
        Assert.False(Vm.Document.IsDirty);
        Assert.Equal(@"C:\元\lost.wav", Vm.Document.Project.Tracks[^1].Clips[0].FilePath);
    }

    [Fact]
    public void 開く_開けなければ探し直し画面を出さない()
    {
        string broken = _dir.File("broken.msproj");
        File.WriteAllText(broken, "{ 壊れている");
        int shown = 0;
        Vm.RelinkDialogHandler = _ =>
        {
            shown++;
            return true;
        };
        Assert.False(OpenFile(broken));
        Assert.Equal(0, shown);
    }

    // ───────── シーケンサー画面：保存 ─────────

    [Fact]
    public void 保存_相対パスを記録する()
    {
        string wav = Wav(Path.Combine("音", "a.wav"));
        Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav) });
        _env.Dialogs.SaveResults.Enqueue(_dir.File("曲.msproj"));
        Assert.True(Vm.Save());
        Assert.Equal("音/a.wav", Vm.Document.Project.Tracks[^1].Clips[0].RelativePath);
        Assert.Equal("音/a.wav", ProjectSerializer.Load(_dir.File("曲.msproj")).Tracks[^1].Clips[0].RelativePath);
    }

    [Fact]
    public void 素材をまとめて保存_未保存なら保存先を選ぶ()
    {
        string wav = Wav(Path.Combine("元", "a.wav"));
        Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav) });

        // 保存先を選ばない：何もしない
        Assert.False(Vm.CollectAndSaveCommand.CanExecute(null) && Vm.CollectAndSave());
        Assert.Equal("無題.msproj", _env.Dialogs.SaveDefaultNames[^1]);
        Assert.Equal(wav, Vm.Document.Project.Tracks[^1].Clips[0].FilePath);

        // 保存先を選ぶ：コピーして保存
        string path = _dir.File("曲.msproj");
        _env.Dialogs.SaveResults.Enqueue(path);
        Vm.CollectAndSaveCommand.Execute(null);
        string copied = Path.Combine(_dir.Path, "曲_素材", "a.wav");
        AudioClipRegion clip = Vm.Document.Project.Tracks[^1].Clips[0];
        Assert.Equal(copied, clip.FilePath);
        Assert.Equal("曲_素材/a.wav", clip.RelativePath);
        Assert.True(File.Exists(copied));
        Assert.False(Vm.Document.IsDirty);
        Assert.Equal(path, Vm.Document.FilePath);
        Assert.Equal("素材をまとめて保存しました：1 個のファイルを「曲_素材」へコピー", _env.Status.Messages[^1]);
        Assert.Empty(_env.Dialogs.Errors);

        // 2回目（保存済み）：保存先を聞かず、もうまとまっているのでコピーしない
        int saves = _env.Dialogs.SaveDefaultNames.Count;
        Assert.True(Vm.CollectAndSave());
        Assert.Equal(saves, _env.Dialogs.SaveDefaultNames.Count);
        Assert.Equal("素材をまとめて保存しました：0 個のファイルを「曲_素材」へコピー", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 素材をまとめて保存_コピーできないファイルを知らせる()
    {
        string wav = Wav("a.wav");
        Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav) });
        File.Delete(wav);
        string path = _dir.File("曲.msproj");
        Vm.Document.MarkSaved(path);
        Assert.True(Vm.CollectAndSave());
        Assert.Equal("次のファイルはコピーできませんでした（見つからない・読めない）。曲ファイルには元の場所のまま保存しました。\na.wav", _env.Dialogs.Errors[^1]);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void 素材をまとめて保存_保存できなければfalse()
    {
        // 保存先と同じ名前のフォルダがある：置き換えられない
        string path = _dir.File("曲.msproj");
        Directory.CreateDirectory(path);
        Vm.Document.MarkSaved(path);
        Assert.False(Vm.CollectAndSave());
        Assert.Contains("保存できませんでした。", _env.Dialogs.Errors[^1]);
    }

    // ───────── シーケンサー画面：ファイルの探し直し ─────────

    [Fact]
    public void 探し直し_見つからないファイルがない()
    {
        Assert.False(Vm.RelinkFiles());
        Assert.Equal("見つからない音声ファイルはありません。", _env.Status.Messages[^1]);
    }

    [Fact]
    public void 探し直し_後から置いたファイルを見つける()
    {
        // 未保存の曲は絶対パスだけで探す
        string wav = Wav("a.wav");
        Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav) });
        Vm.Document.Project.Tracks[^1].Clips[0].FilePath = @"C:\元\a.wav";
        int shown = 0;
        Vm.RelinkDialogHandler = _ =>
        {
            shown++;
            return false;
        };
        Assert.False(Vm.RelinkFiles());
        Assert.Equal(1, shown);

        // 曲を保存した場所の隣にあれば、画面を出さずに直す
        Vm.Document.MarkSaved(_dir.File("曲.msproj"));
        Assert.True(Vm.RelinkFilesCommand.CanExecute(null));
        Vm.RelinkFilesCommand.Execute(null);
        Assert.Equal(wav, Vm.Document.Project.Tracks[^1].Clips[0].FilePath);
        Assert.Equal("1 個の音声クリップの場所を直しました。", _env.Status.Messages[^1]);
        Assert.True(Vm.Document.IsDirty);
        Assert.Equal(1, shown);
    }

    [Fact]
    public void 探し直し_一部を直して残りは画面で()
    {
        string wav = Wav("a.wav");
        Vm.AddAudioTracks(new[] { new AudioTrackSource("", wav), new AudioTrackSource("", Wav("b.wav")) });
        Vm.Document.MarkSaved(_dir.File("曲.msproj"));
        List<AudioClipRegion> clips = Vm.Document.Project.Tracks.Where(t => t.IsAudio).SelectMany(t => t.Clips).ToList();
        clips[0].FilePath = @"C:\元\a.wav";
        clips[1].FilePath = @"C:\元\ない.wav";

        // 画面はキャンセルでも、直した分があれば true
        Vm.RelinkDialogHandler = _ => false;
        Assert.True(Vm.RelinkFiles());
        Assert.Equal(wav, clips[0].FilePath);

        // 直す分がなく画面もキャンセル
        Assert.False(Vm.RelinkFiles());

        // 画面で場所を指定して反映
        string moved = Wav(Path.Combine("移動先", "ない.wav"));
        _env.Dialogs.OpenResults.Enqueue(new[] { moved });
        Vm.RelinkDialogHandler = d =>
        {
            d.Locate(d.Items[0]);
            return true;
        };
        Assert.True(Vm.RelinkFiles());
        Assert.Equal(moved, clips[1].FilePath);
    }
}
