using MusicSoftware.Core.Controls;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Settings;
using MusicSoftware.Player.Features;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests;

/// <summary>
/// 練習向けの機能（Issue #173）のテスト：A-B の区間をまとめて決める・波形のドラッグ・区間の保存・
/// キーと速度を曲ごとに覚える・くり返すたびに速くする・続きから再生。
/// </summary>
public class PracticeTests
{
    private readonly PlayerFixture _f = new();

    private static string Song(int i) => TestPaths.Song(i);

    private static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);

    // ═════════════ ABRepeat.Set ═════════════

    [Fact]
    public void AB_まとめて決める_受け付けて繰り返す()
    {
        var ab = new ABRepeat();
        Assert.True(ab.Set(Sec(10), Sec(20)));
        Assert.Equal(ABRepeatState.Active, ab.State);
        Assert.Equal(Sec(10), ab.PointA);
        Assert.Equal(Sec(20), ab.PointB);
        Assert.Equal(Sec(10), ab.CheckJump(Sec(20)));
    }

    [Fact]
    public void AB_まとめて決める_Aが負なら0()
    {
        var ab = new ABRepeat();
        Assert.True(ab.Set(Sec(-3), Sec(5)));
        Assert.Equal(TimeSpan.Zero, ab.PointA);
    }

    /// <summary>B−A がいちばん短い長さ未満（逆向き・同じ・少し短い）なら受け付けず、前の状態のまま。ちょうどなら受け付ける。</summary>
    [Theory]
    [InlineData(10, 5, false)]
    [InlineData(10, 10, false)]
    [InlineData(10, 10.099, false)]
    [InlineData(10, 10.1, true)]
    public void AB_まとめて決める_短い区間(double a, double b, bool accepted)
    {
        var ab = new ABRepeat();
        ab.Set(Sec(1), Sec(2));
        Assert.Equal(accepted, ab.Set(Sec(a), Sec(b)));
        Assert.Equal(accepted ? Sec(a) : Sec(1), ab.PointA);
        Assert.Equal(ABRepeatState.Active, ab.State);
    }

    // ═════════════ PracticeRules ═════════════

    /// <summary>
    /// 続きから再生する条件。A=設定オン、B=曲が10分以上、C=止めた位置が5秒以上、D=止めた位置が終わりの10秒より前 の複数条件網羅（16通り）。
    /// すべて真のときだけ true。
    /// </summary>
    [Theory]
    [MemberData(nameof(ResumeCombinations))]
    public void 続きから再生_条件の組み合わせ(bool a, bool b, bool c, bool d)
    {
        TimeSpan duration = b ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(10) - Sec(1);
        TimeSpan saved = !c ? Sec(4.9) : d ? duration - Sec(10.1) : duration - Sec(10);
        Assert.Equal(a && b && c && d, PracticeRules.ShouldResume(a, saved, duration));
    }

    public static TheoryData<bool, bool, bool, bool> ResumeCombinations()
    {
        var data = new TheoryData<bool, bool, bool, bool>();
        for (int i = 0; i < 16; i++)
        {
            data.Add((i & 8) != 0, (i & 4) != 0, (i & 2) != 0, (i & 1) != 0);
        }

        return data;
    }

    [Fact]
    public void 続きから再生_境目()
    {
        TimeSpan ten = TimeSpan.FromMinutes(10);
        Assert.True(PracticeRules.ShouldResume(true, Sec(5), ten));                 // ちょうど5秒は続きから
        Assert.False(PracticeRules.ShouldResume(true, ten - Sec(10), ten));         // 終わりの10秒ちょうどは最初から
        Assert.True(PracticeRules.ShouldResume(true, Sec(300), TimeSpan.FromHours(1)));
    }

    /// <summary>くり返したときの速度（判定条件：今がすでに上限以上か、足して上限を超えるか）。</summary>
    [Theory]
    [InlineData(1.0, 5, 1.0, 1.0)]     // 上限ちょうど → そのまま
    [InlineData(1.2, 5, 1.0, 1.2)]     // 上限より速い → そのまま（下げない）
    [InlineData(0.7, 5, 1.0, 0.75)]    // 足す
    [InlineData(0.95, 10, 1.0, 1.0)]   // 超える → 上限
    [InlineData(0.5, 10, 0.75, 0.6)]
    public void くり返すたびに速く_次の速度(double current, int step, double target, double expected) =>
        Assert.Equal(expected, PracticeRules.NextRampSpeed(current, step, target), 6);

    [Fact]
    public void 選択肢()
    {
        Assert.Equal([5, 10], PracticeRules.RampStepChoices);
        Assert.Contains(1.0, PracticeRules.RampTargetChoices);
    }

    // ═════════════ SongMemory ═════════════

    [Fact]
    public void 記録_引数のチェック()
    {
        var store = new MemorySettingsStore();
        Assert.Throws<ArgumentNullException>(() => new SongMemory(null!, _f.Time));
        Assert.Throws<ArgumentNullException>(() => new SongMemory(store, null!));
        Assert.Throws<ArgumentException>(() => new SongMemory(store, _f.Time, " "));
        var memory = new SongMemory(store, _f.Time);
        Assert.Throws<ArgumentException>(() => memory.Touch(string.Empty));
        Assert.Null(memory.Find(string.Empty));
        Assert.Null(memory.Find(null!));
    }

    [Fact]
    public void 記録_読み込み_パスが空の曲は捨て_区間がnullなら空にする()
    {
        var store = new MemorySettingsStore();
        store.Sections[SongMemory.Section] = new SongMemoryData
        {
            Songs =
            [
                new SongRecord { Path = Song(0), Sections = null! },
                new SongRecord { Path = string.Empty },
                new SongRecord { Path = Song(1), PositionSeconds = 30 },
            ],
        };
        var memory = new SongMemory(store, _f.Time);
        Assert.Equal(2, memory.Count);
        Assert.Empty(memory.Find(Song(0))!.Sections);
        Assert.Equal(30, memory.Find(Song(1).ToUpperInvariant())!.PositionSeconds);   // 大文字・小文字は区別しない
        Assert.Null(memory.Find(Song(2)));
    }

    [Fact]
    public void 記録_一覧がnullでも読める()
    {
        var store = new MemorySettingsStore();
        store.Sections[SongMemory.Section] = new SongMemoryData { Songs = null! };
        Assert.Equal(0, new SongMemory(store, _f.Time).Count);
    }

    [Fact]
    public void 記録_Touchは作るか同じものを返し_使った日時を今にする()
    {
        var memory = new SongMemory(new MemorySettingsStore(), _f.Time);
        SongRecord first = memory.Touch(Song(0));
        Assert.Equal(_f.Time.Now, first.LastUsed);
        _f.Time.Advance(TimeSpan.FromMinutes(1));
        SongRecord again = memory.Touch(Song(0));
        Assert.Same(first, again);
        Assert.Equal(_f.Time.Now, again.LastUsed);
        Assert.Equal(1, memory.Count);
    }

    [Fact]
    public void 記録_保存は上限を超えた古い曲から消して書き出す()
    {
        var store = new CountingStore();
        var memory = new SongMemory(store, _f.Time);
        for (int i = 0; i < SongMemory.MaxSongs + 2; i++)
        {
            memory.Touch($"/m/{i:000}.mp3");
            _f.Time.Advance(TimeSpan.FromSeconds(1));
        }

        memory.Save();
        Assert.Equal(SongMemory.MaxSongs, memory.Count);
        Assert.Null(memory.Find("/m/000.mp3"));
        Assert.Null(memory.Find("/m/001.mp3"));
        Assert.NotNull(memory.Find("/m/002.mp3"));
        Assert.Equal(1, store.Flushes);
        var saved = (SongMemoryData)store.Sections[SongMemory.Section];
        Assert.Equal(SongMemory.MaxSongs, saved.Songs.Count);
        Assert.Equal("/m/002.mp3", saved.Songs[0].Path);   // パスの順

        memory.Save();   // 上限以内なら消さない
        Assert.Equal(SongMemory.MaxSongs, memory.Count);
    }

    [Fact]
    public void 記録_専用のファイルに保存して読み戻せる()
    {
        string folder = Path.Combine(Path.GetTempPath(), "player-songs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var memory = new SongMemory(SongMemory.OpenFileStore(folder, NullLogger.Instance), _f.Time);
            SongRecord record = memory.Touch(Song(0));
            record.PositionSeconds = 61.5;
            record.PitchSemitones = -2;
            record.Speed = 0.75;
            record.Sections.Add(new SongSection { Name = "ソロ", StartSeconds = 70, EndSeconds = 92 });
            memory.Save();
            Assert.True(File.Exists(Path.Combine(folder, SongMemory.FileName)));

            var reread = new SongMemory(SongMemory.OpenFileStore(folder, NullLogger.Instance), _f.Time);
            SongRecord back = reread.Find(Song(0))!;
            Assert.Equal(61.5, back.PositionSeconds);
            Assert.Equal(-2, back.PitchSemitones);
            Assert.Equal(0.75, back.Speed);
            Assert.Equal(_f.Time.Now, back.LastUsed);
            Assert.Equal("ソロ（1:10～1:32）", Assert.Single(back.Sections).DisplayText);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // ═════════════ 画面（PlayerViewModel） ═════════════

    private PlayerViewModel Playing(int tracks = 2)
    {
        PlayerViewModel vm = _f.CreateWithTracks(tracks);
        vm.PlayPause();
        return vm;
    }

    private SongMemory Memory() => new(_f.Settings, _f.Time, ModeIds.Player + ".songs");

    [Fact]
    public void 区間の表示_なし_Aだけ_AとB()
    {
        PlayerViewModel vm = Playing();
        Assert.True(double.IsNaN(vm.LoopStartRatio));
        Assert.True(double.IsNaN(vm.LoopEndRatio));

        _f.Engine.Position = Sec(25);
        vm.PressABRepeat();
        Assert.Equal(0.25, vm.LoopStartRatio);
        Assert.True(double.IsNaN(vm.LoopEndRatio));

        _f.Engine.Position = Sec(50);
        vm.PressABRepeat();
        Assert.Equal(0.25, vm.LoopStartRatio);
        Assert.Equal(0.5, vm.LoopEndRatio);

        _f.Engine.Duration = TimeSpan.Zero;   // 長さが分からないときは 0
        Assert.Equal(0, vm.LoopStartRatio);
    }

    [Fact]
    public void ドラッグ_曲がなければ何もしない_命令も使えない()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.False(vm.SetLoopRangeCommand.CanExecute(new LoopRange(0.1, 0.2)));
        vm.SetLoopRange(new LoopRange(0.1, 0.2));
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
    }

    [Fact]
    public void ドラッグ_区間を決める_短すぎる区間は前のまま_範囲外は丸める()
    {
        PlayerViewModel vm = Playing();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(vm.SetLoopRangeCommand.CanExecute(null));

        vm.SetLoopRangeCommand.Execute(new LoopRange(0.1, 0.3));
        Assert.Equal(ABRepeatState.Active, vm.ABRepeatState);
        Assert.Equal("A=0:10 ～ B=0:30", vm.ABRepeatText);
        Assert.Contains(nameof(PlayerViewModel.LoopStartRatio), changed);
        Assert.Contains(nameof(PlayerViewModel.LoopEndRatio), changed);

        changed.Clear();
        vm.SetLoopRange(new LoopRange(0.5, 0.5005));   // 0.05 秒 → 受け付けない
        Assert.Equal("A=0:10 ～ B=0:30", vm.ABRepeatText);
        Assert.Empty(changed);

        vm.SetLoopRange(new LoopRange(-1, 2));
        Assert.Equal("A=0:00 ～ B=1:40", vm.ABRepeatText);

        vm.SetLoopRangeCommand.Execute("違う型");   // LoopRange 以外は (0,0) とみなして受け付けない
        Assert.Equal("A=0:00 ～ B=1:40", vm.ABRepeatText);
    }

    /// <summary>
    /// 区間の保存の条件。A=曲を読み込んでいる、B=A-B が繰り返し中 の複数条件網羅（命令が使えるかとメッセージ）。
    /// </summary>
    [Fact]
    public void 区間の保存_曲とABが両方そろったときだけ()
    {
        // A=偽・B=偽
        PlayerViewModel vm = _f.CreateWithTracks(1);
        Assert.False(vm.SaveSectionCommand.CanExecute(null));
        vm.SaveSection();
        Assert.Contains("A-B の区間を決めてから保存してください", _f.Status.Messages);

        // A=真・B=偽
        vm.PlayPause();
        Assert.False(vm.SaveSectionCommand.CanExecute(null));
        _f.Engine.Position = Sec(10);
        vm.PressABRepeat();   // A だけ
        Assert.False(vm.SaveSectionCommand.CanExecute(null));
        _f.Status.Messages.Clear();
        vm.SaveSection();
        Assert.Contains("A-B の区間を決めてから保存してください", _f.Status.Messages);

        // A=真・B=真
        _f.Engine.Position = Sec(20);
        vm.PressABRepeat();
        Assert.True(vm.SaveSectionCommand.CanExecute(null));

        // A=偽・B=真 は起きない：曲を閉じると A-B も解除する（再生中の曲を一覧から外したとき）
        vm.RemoveAt(0);
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
        Assert.True(double.IsNaN(vm.LoopStartRatio));
        Assert.False(vm.SaveSectionCommand.CanExecute(null));
    }

    [Fact]
    public void 区間の保存_名前なしは番号_同じ名前は置き換え_始まりの順に並べる()
    {
        PlayerViewModel vm = Playing();
        vm.SetLoopRange(new LoopRange(0.5, 0.6));
        vm.SaveSectionCommand.Execute(null);
        Assert.Equal("区間 1", Assert.Single(vm.Sections).Name);
        Assert.Equal("区間 1", vm.SelectedSection!.Name);
        Assert.True(vm.DeleteSectionCommand.CanExecute(null));
        Assert.Contains("区間「区間 1」を保存しました", _f.Status.Messages);

        vm.SetLoopRange(new LoopRange(0.1, 0.2));
        vm.NewSectionName = "  イントロ ";
        vm.SaveSection();
        Assert.Equal(string.Empty, vm.NewSectionName);
        Assert.Equal(["イントロ", "区間 1"], vm.Sections.Select(x => x.Name));

        vm.SetLoopRange(new LoopRange(0.7, 0.8));
        vm.NewSectionName = "区間 3";
        vm.SaveSection();
        vm.SetLoopRange(new LoopRange(0.85, 0.9));
        vm.SaveSection();   // 3つあるので「区間 4」から探す
        Assert.Equal("区間 4", vm.Sections[^1].Name);

        vm.SetLoopRange(new LoopRange(0.3, 0.4));
        vm.NewSectionName = "いんとろ";
        vm.SaveSection();
        vm.SetLoopRange(new LoopRange(0.3, 0.4));
        vm.NewSectionName = "イントロ";
        vm.SaveSection();   // 同じ名前 → 置き換えて位置で並べ直す
        Assert.Equal(5, vm.Sections.Count);
        Assert.Equal(30, vm.Sections.Single(x => x.Name == "イントロ").StartSeconds);
        Assert.Equal(vm.Sections.Select(x => x.StartSeconds).OrderBy(x => x), vm.Sections.Select(x => x.StartSeconds));

        vm.NewSectionName = null!;
        Assert.Equal(string.Empty, vm.NewSectionName);

        // 保存した記録に残っている
        Assert.Equal(5, Memory().Find(Song(0))!.Sections.Count);
    }

    [Fact]
    public void 区間の保存_番号の名前が使われていれば次の番号()
    {
        PlayerViewModel vm = Playing();
        vm.SetLoopRange(new LoopRange(0.1, 0.2));
        vm.NewSectionName = "区間 2";
        vm.SaveSection();
        vm.SetLoopRange(new LoopRange(0.3, 0.4));
        vm.SaveSection();   // 1つあるので「区間 2」から探す → 使われているので「区間 3」
        Assert.Equal(["区間 2", "区間 3"], vm.Sections.Select(x => x.Name));
    }

    [Fact]
    public void 区間の保存_同じ名前は大文字小文字を区別せず置き換える()
    {
        PlayerViewModel vm = Playing();
        vm.SetLoopRange(new LoopRange(0.1, 0.2));
        vm.NewSectionName = "Solo";
        vm.SaveSection();
        vm.SetLoopRange(new LoopRange(0.3, 0.4));
        vm.NewSectionName = "SOLO";
        vm.SaveSection();
        Assert.Equal("SOLO", Assert.Single(vm.Sections).Name);
    }

    [Fact]
    public void 区間を選ぶ_その区間をくり返しAへ移動_同じ区間やnullでは何もしない()
    {
        PlayerViewModel vm = Playing();
        vm.SetLoopRange(new LoopRange(0.2, 0.3));
        vm.NewSectionName = "A";
        vm.SaveSection();
        vm.SetLoopRange(new LoopRange(0.6, 0.7));
        vm.NewSectionName = "B";
        vm.SaveSection();
        SongSection first = vm.Sections[0];

        _f.Engine.Position = Sec(90);
        vm.SelectedSection = first;
        Assert.Equal("A=0:20 ～ B=0:30", vm.ABRepeatText);
        Assert.Equal(20, vm.PositionSeconds);

        _f.Engine.Position = Sec(90);
        vm.SelectedSection = first;        // 同じものを選び直しても動かない
        Assert.Equal(Sec(90), _f.Engine.Position);

        vm.SelectedSection = null;
        Assert.False(vm.DeleteSectionCommand.CanExecute(null));
        Assert.Equal("A=0:20 ～ B=0:30", vm.ABRepeatText);   // 今の A-B はそのまま
    }

    [Fact]
    public void 区間を選ぶ_壊れた区間は使わない()
    {
        PlayerViewModel vm = Playing();
        vm.SelectedSection = new SongSection { Name = "x", StartSeconds = 30, EndSeconds = 30 };
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
    }

    [Fact]
    public void 区間を選ぶ_曲を読み込む前は反映しない_消すこともしない()
    {
        PlayerViewModel vm = _f.CreateWithTracks(1);
        var section = new SongSection { Name = "x", StartSeconds = 10, EndSeconds = 20 };
        vm.SelectedSection = section;
        Assert.Equal(ABRepeatState.Off, vm.ABRepeatState);
        Assert.True(vm.DeleteSectionCommand.CanExecute(null));
        vm.DeleteSection();   // 曲がない → 何もしない
        Assert.Same(section, vm.SelectedSection);
    }

    [Fact]
    public void 区間を消す_選んでいなければ何もしない_選んだ区間を消して保存()
    {
        PlayerViewModel vm = Playing();
        vm.DeleteSection();
        Assert.DoesNotContain(_f.Status.Messages, m => m.Contains("消しました"));

        vm.SetLoopRange(new LoopRange(0.2, 0.3));
        vm.NewSectionName = "サビ";
        vm.SaveSection();
        vm.DeleteSectionCommand.Execute(null);
        Assert.Empty(vm.Sections);
        Assert.Null(vm.SelectedSection);
        Assert.Contains("区間「サビ」を消しました", _f.Status.Messages);
        Assert.Equal(ABRepeatState.Active, vm.ABRepeatState);
        Assert.Empty(Memory().Find(Song(0))!.Sections);
    }

    [Fact]
    public void 区間の一覧は曲ごと_曲を閉じると空()
    {
        PlayerViewModel vm = Playing();
        vm.SetLoopRange(new LoopRange(0.2, 0.3));
        vm.SaveSection();
        vm.Next(true);
        Assert.Empty(vm.Sections);
        vm.Previous();   // 0 秒なので前の曲へ
        Assert.Single(vm.Sections);

        _f.Engine.FailingPaths.Add(Song(1));
        vm.Next(true);   // 読めない → 閉じる
        Assert.Empty(vm.Sections);
    }

    // ───────────── 再生位置の記録・続きから ─────────────

    private PlayerViewModel LongSongs()
    {
        _f.Engine.Duration = TimeSpan.FromMinutes(12);
        return Playing();
    }

    [Fact]
    public void 続きから_曲を変えると位置を覚え_戻ると続きから再生()
    {
        PlayerViewModel vm = LongSongs();
        _f.Engine.Position = TimeSpan.FromMinutes(3);
        vm.Next(true);
        Assert.Equal(180, Memory().Find(Song(0))!.PositionSeconds);
        Assert.Equal(TimeSpan.Zero, _f.Engine.Position);   // 次の曲は記録なし → 最初から

        _f.Engine.Position = Sec(2);
        vm.PlayTrack(vm.Tracks[0]);
        Assert.Equal(TimeSpan.FromMinutes(3), _f.Engine.Position);
        Assert.Contains("前回の続き（3:00）から再生します", _f.Status.Messages);
        Assert.Equal(2, Memory().Find(Song(1))!.PositionSeconds);
    }

    [Fact]
    public void 続きから_設定がオフなら最初から()
    {
        PlayerViewModel vm = LongSongs();
        vm.ResumeLongTracks = false;
        _f.Engine.Position = TimeSpan.FromMinutes(3);
        vm.Next(true);
        vm.PlayTrack(vm.Tracks[0]);
        Assert.Equal(TimeSpan.Zero, _f.Engine.Position);
    }

    [Fact]
    public void 続きから_最後まで聴いた曲は次は最初から()
    {
        PlayerViewModel vm = LongSongs();
        _f.Engine.Position = TimeSpan.FromMinutes(5);
        _f.Engine.RaiseEnded();
        Assert.Equal(0, Memory().Find(Song(0))!.PositionSeconds);
    }

    [Fact]
    public void 続きから_終了の保存でも位置を覚える_曲がなければ記録しない()
    {
        PlayerViewModel empty = _f.CreateViewModel();
        empty.SaveState();
        Assert.Equal(0, Memory().Count);

        PlayerViewModel vm = LongSongs();
        _f.Engine.Position = TimeSpan.FromMinutes(4);
        vm.SaveState();
        Assert.Equal(240, Memory().Find(Song(0))!.PositionSeconds);
    }

    [Fact]
    public void 記録_曲の名前はあるが再生エンジンが閉じていれば記録しない()
    {
        PlayerViewModel vm = LongSongs();
        _f.Engine.Position = TimeSpan.FromMinutes(4);
        _f.Engine.Unload();
        vm.SaveState();
        Assert.Null(Memory().Find(Song(0)));
    }

    [Fact]
    public void 記録_専用の保存先を渡せばそちらへ保存する()
    {
        var store = new CountingStore();
        _f.SongStore = store;
        PlayerViewModel vm = Playing();
        vm.SaveState();
        Assert.True(store.Sections.ContainsKey(SongMemory.Section));
        Assert.False(_f.Settings.Sections.ContainsKey(ModeIds.Player + ".songs"));
    }

    // ───────────── キーと速度を曲ごとに ─────────────

    [Fact]
    public void 曲ごとのキーと速度_オフなら曲を変えてもそのまま()
    {
        PlayerViewModel vm = Playing();
        vm.PitchSemitones = 3;
        vm.Speed = 0.8;
        vm.Next(true);
        Assert.Equal(3, vm.PitchSemitones);
        Assert.Equal(0.8, vm.Speed);
        Assert.Null(Memory().Find(Song(0))!.PitchSemitones);   // オフのときは覚えない
    }

    [Fact]
    public void 曲ごとのキーと速度_オンなら曲ごとに覚えて戻す_覚えていない曲は元のキーと等速()
    {
        PlayerViewModel vm = Playing();
        vm.PitchSemitones = 3;
        vm.Speed = 0.8;
        vm.RememberPitchSpeedPerSong = true;   // オンにした時点の今の曲の値を覚える
        Assert.Equal(3, Memory().Find(Song(0))!.PitchSemitones);

        vm.Next(true);
        Assert.Equal(0, vm.PitchSemitones);
        Assert.Equal(1.0, vm.Speed);
        vm.PitchSemitones = -2;

        vm.PlayTrack(vm.Tracks[0]);
        Assert.Equal(3, vm.PitchSemitones);
        Assert.Equal(0.8, vm.Speed);
        Assert.Equal(-2, Memory().Find(Song(1))!.PitchSemitones);

        vm.RememberPitchSpeedPerSong = true;    // 同じ値 → 何もしない
        vm.RememberPitchSpeedPerSong = false;   // オフにしても覚えた値は消さない
        Assert.False(vm.RememberPitchSpeedPerSong);
        Assert.Equal(3, Memory().Find(Song(0))!.PitchSemitones);
    }

    [Fact]
    public void 曲ごとのキーと速度_位置だけ覚えた曲は元のキーと等速()
    {
        _f.Engine.Duration = TimeSpan.FromMinutes(12);
        PlayerViewModel vm = Playing();
        _f.Engine.Position = TimeSpan.FromMinutes(2);
        vm.Next(true);   // 位置だけ覚える（オフ）
        vm.PitchSemitones = 5;
        vm.RememberPitchSpeedPerSong = true;
        vm.PlayTrack(vm.Tracks[0]);
        Assert.Equal(0, vm.PitchSemitones);
        Assert.Equal(1.0, vm.Speed);
        Assert.Equal(TimeSpan.FromMinutes(2), _f.Engine.Position);
    }

    // ───────────── くり返すたびに速く ─────────────

    [Fact]
    public void くり返すたびに速く_オフなら速度はそのまま()
    {
        PlayerViewModel vm = Playing();
        vm.Speed = 0.7;
        vm.SetLoopRange(new LoopRange(0.1, 0.2));
        _f.Engine.Position = Sec(21);
        vm.Tick();
        Assert.Equal(0.7, vm.Speed);
    }

    [Fact]
    public void くり返すたびに速く_戻るたびに上げ_上限で止める()
    {
        PlayerViewModel vm = Playing();
        vm.Speed = 0.8;
        vm.SpeedRampEnabled = true;
        vm.SpeedRampStepPercent = 10;
        vm.SpeedRampTarget = 0.9;
        vm.SetLoopRange(new LoopRange(0.1, 0.2));

        _f.Engine.Position = Sec(15);
        vm.Tick();                     // 戻らない → そのまま
        Assert.Equal(0.8, vm.Speed);

        _f.Engine.Position = Sec(21);
        vm.Tick();
        Assert.Equal(0.9, vm.Speed);
        Assert.Contains("速度を 0.90倍 にしました", _f.Status.Messages);
        _f.Status.Messages.Clear();

        _f.Engine.Position = Sec(21);
        vm.Tick();                     // 上限 → もう上げない・知らせない
        Assert.Equal(0.9, vm.Speed);
        Assert.Empty(_f.Status.Messages);
    }

    [Fact]
    public void くり返すたびに速く_選択肢にない割合は最初の選択肢_上限は速度の範囲に丸める()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.Equal(5, vm.SpeedRampStepPercent);
        Assert.Equal(1.0, vm.SpeedRampTarget);
        Assert.Same(PracticeRules.RampStepChoices, vm.SpeedRampStepChoices);
        Assert.Same(PracticeRules.RampTargetChoices, vm.SpeedRampTargetChoices);
        vm.SpeedRampStepPercent = 10;
        Assert.Equal(10, vm.SpeedRampStepPercent);
        vm.SpeedRampStepPercent = 3;
        Assert.Equal(5, vm.SpeedRampStepPercent);
        vm.SpeedRampTarget = 9;
        Assert.Equal(2.0, vm.SpeedRampTarget);
        vm.SpeedRampTarget = 0.1;
        Assert.Equal(0.5, vm.SpeedRampTarget);
    }

    // ───────────── 設定の保存と復元 ─────────────

    [Fact]
    public void 設定_既定値()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        Assert.False(vm.RememberPitchSpeedPerSong);
        Assert.True(vm.ResumeLongTracks);
        Assert.False(vm.SpeedRampEnabled);
        Assert.Empty(vm.Sections);
        Assert.Null(vm.SelectedSection);
        Assert.Equal(string.Empty, vm.NewSectionName);
    }

    [Fact]
    public void 設定_保存して復元()
    {
        PlayerViewModel vm = _f.CreateViewModel();
        vm.RememberPitchSpeedPerSong = true;
        vm.ResumeLongTracks = false;
        vm.SpeedRampEnabled = true;
        vm.SpeedRampStepPercent = 10;
        vm.SpeedRampTarget = 1.25;
        vm.SaveState();
        var saved = (PlayerSettings)_f.Settings.Sections[ModeIds.Player];
        Assert.True(saved.RememberPitchSpeedPerSong);
        Assert.False(saved.ResumeLongTracks);
        Assert.True(saved.SpeedRampEnabled);
        Assert.Equal(10, saved.SpeedRampStepPercent);
        Assert.Equal(1.25, saved.SpeedRampTarget);

        PlayerViewModel restored = _f.CreateViewModel();
        Assert.True(restored.RememberPitchSpeedPerSong);
        Assert.False(restored.ResumeLongTracks);
        Assert.True(restored.SpeedRampEnabled);
        Assert.Equal(10, restored.SpeedRampStepPercent);
        Assert.Equal(1.25, restored.SpeedRampTarget);
    }

    private sealed class CountingStore : ISettingsStore
    {
        public Dictionary<string, object> Sections { get; } = new();

        public int Flushes { get; private set; }

        public T Load<T>(string section) where T : class, new() =>
            Sections.TryGetValue(section, out object? v) && v is T t ? t : new T();

        public void Save<T>(string section, T value) where T : class => Sections[section] = value;

        public void Flush() => Flushes++;
    }
}
