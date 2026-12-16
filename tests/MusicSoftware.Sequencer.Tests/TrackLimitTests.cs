using MusicSoftware.Core.Modes;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// トラック数の上限（32）と、トラック一覧の縮小表示のテスト（Issue #117）。
/// テスト仕様書（シーケンサー）3.30 の判定表に対応する。
/// </summary>
public class TrackLimitTests
{
    [Fact]
    public void 上限は32本()
    {
        Assert.Equal(32, SequencerProject.MaxTracks);
    }

    [Fact]
    public void 以前の上限16本を超えて上限まで追加でき_上限で止まる()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());

        // 以前の上限（16本）を超えても追加できる
        while (vm.Tracks.Count < 16)
        {
            Assert.True(vm.AddTrack());
        }

        Assert.True(vm.AddTrackCommand.CanExecute(null));
        Assert.True(vm.AddAudioTrackCommand.CanExecute(null));
        Assert.True(vm.AddTrack());
        Assert.Equal(17, vm.Tracks.Count);

        // 上限の1つ手前（判定 Count < Max が真）
        while (vm.Tracks.Count < SequencerProject.MaxTracks - 1)
        {
            Assert.True(vm.AddTrack());
        }

        Assert.True(vm.AddTrackCommand.CanExecute(null));

        // 上限ちょうど（判定 Count < Max が偽）
        Assert.True(vm.AddTrack());
        Assert.Equal(SequencerProject.MaxTracks, vm.Tracks.Count);
        Assert.False(vm.AddTrackCommand.CanExecute(null));
        Assert.False(vm.AddAudioTrackCommand.CanExecute(null));
        Assert.False(vm.AddTrack());
        Assert.Equal("トラックは 32 個までです。", env.Status.Messages[^1]);
    }

    [Fact]
    public void 上限の本数で保存して読み込んでも減らない()
    {
        var project = new SequencerProject();
        for (int i = 0; i < SequencerProject.MaxTracks; i++)
        {
            project.Tracks.Add(new SequencerTrack { Name = $"T{i + 1}" });
        }

        SequencerProject loaded = MusicSoftware.Sequencer.IO.ProjectSerializer.Deserialize(
            MusicSoftware.Sequencer.IO.ProjectSerializer.Serialize(project));
        Assert.Equal(SequencerProject.MaxTracks, loaded.Tracks.Count);
        Assert.Equal("T32", loaded.Tracks[^1].Name);
    }

    [Fact]
    public void 縮小表示_既定は通常表示_切り替えると通知して設定に保存する()
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        // 既定：縮小しない（音量・パンの行を出す）
        Assert.False(vm.CompactTrackList);
        Assert.True(vm.ShowTrackDetails);

        // 同じ値なら通知しない（判定 偽）
        vm.CompactTrackList = false;
        Assert.Empty(names);

        // 変えると両方を通知する（判定 真）
        vm.CompactTrackList = true;
        Assert.True(vm.CompactTrackList);
        Assert.False(vm.ShowTrackDetails);
        Assert.Equal(new[] { nameof(vm.CompactTrackList), nameof(vm.ShowTrackDetails) }, names);

        vm.SaveSettings();
        var saved = (SequencerSettings)env.Settings.Values[ModeIds.Sequencer];
        Assert.True(saved.CompactTrackList);

        // 戻す
        vm.CompactTrackList = false;
        Assert.True(vm.ShowTrackDetails);
        Assert.Equal(4, names.Count);
    }

    [Fact]
    public void 縮小表示_保存した設定で始まる()
    {
        var env = new TestEnvironment();
        env.Settings.Values[ModeIds.Sequencer] = new SequencerSettings { CompactTrackList = true };
        using var vm = new SequencerViewModel(env.CreateContext());
        Assert.True(vm.CompactTrackList);
        Assert.False(vm.ShowTrackDetails);
    }
    // ───── MIDI 書き出しのチャンネル共有（MidiFileConverter.SharedChannelTrackCount） ─────
    // 1トラックごとの条件: A=音声トラック、B=ドラムの印（IsDrum）、C=GM のドラムキット
    // 数える（ドラム以外の MIDI トラック）= !A && !(B || C)。数 = max(0, 数えた本数 - 15)
    // 複数条件網羅（A,B,C の 8 通り）
    [Theory]
    [InlineData(false, false, false, 1)] // MIDI・旋律 → 数える
    [InlineData(false, false, true, 0)]  // GM ドラムキット → ドラムのチャンネル
    [InlineData(false, true, false, 0)]  // ドラムの印 → ドラムのチャンネル
    [InlineData(false, true, true, 0)]
    [InlineData(true, false, false, 0)]  // 音声トラック → MIDI に書かない
    [InlineData(true, false, true, 0)]
    [InlineData(true, true, false, 0)]
    [InlineData(true, true, true, 0)]
    public void チャンネル共有_数えるトラックの条件(bool audio, bool drum, bool gmKit, int expected)
    {
        // 旋律のトラック 15 本（チャンネルがちょうど埋まる）に、調べるトラックを1本足す
        var project = new SequencerProject();
        for (int i = 0; i < 15; i++)
        {
            project.Tracks.Add(new SequencerTrack());
        }

        project.Tracks.Add(new SequencerTrack
        {
            Kind = audio ? TrackKind.Audio : TrackKind.Midi,
            IsDrum = drum,
            InstrumentPreset = gmKit ? "GMドラム: スタンダード" : "GM: アコースティックピアノ",
        });

        Assert.Equal(expected, MidiFileConverter.SharedChannelTrackCount(project));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 0)]  // 境界：ちょうど 15 本は共有しない
    [InlineData(16, 1)]  // 境界：16 本目から共有する
    [InlineData(32, 17)] // 上限いっぱい
    public void チャンネル共有_旋律のトラック数と境界(int melodic, int expected)
    {
        var project = new SequencerProject();
        for (int i = 0; i < melodic; i++)
        {
            project.Tracks.Add(new SequencerTrack());
        }

        Assert.Equal(expected, MidiFileConverter.SharedChannelTrackCount(project));
    }

    [Fact]
    public void チャンネル共有_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => MidiFileConverter.SharedChannelTrackCount(null!));
    }

    [Theory]
    [InlineData(15, false)] // 共有なし → 注意を付けない
    [InlineData(16, true)]  // 共有あり → 注意を付ける
    public void MIDI書き出し_チャンネルを共有するときだけ注意を出す(int melodic, bool warned)
    {
        var env = new TestEnvironment();
        using var vm = new SequencerViewModel(env.CreateContext());
        while (vm.Tracks.Count < melodic)
        {
            Assert.True(vm.AddTrack());
        }

        string dir = Path.Combine(Path.GetTempPath(), "ms-track-limit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            env.Dialogs.SaveResults.Enqueue(Path.Combine(dir, "a.mid"));
            Assert.True(vm.ExportMidi());
            string message = env.Status.Messages[^1];
            Assert.StartsWith("MIDI に書き出しました：a.mid", message);
            Assert.Equal(warned, message.Contains("1 トラックはほかのトラックとチャンネルを共有しています", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
