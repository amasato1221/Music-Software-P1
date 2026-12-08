using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>SequencerViewModel のドラム・ステップ入力まわりのテスト。</summary>
public sealed class DrumRowsViewModelTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext(), DrumTestUtil.Library(_dir, logger: _env.Logger));

    private SequencerProject Project => Vm.Document.Project;

    public void Dispose()
    {
        _vm?.Dispose();
        _dir.Dispose();
    }

    private static DrumSoundInfo Sound(int note) => DrumMap.Sounds.Single(s => s.Note == note);

    [Fact]
    public void 既定のライブラリでも作れる()
    {
        using var vm = new SequencerViewModel(_env.CreateContext());
        Assert.NotNull(vm.Drums);
        Assert.EndsWith("Drums", SequencerMode.BuiltInDrumDirectory);
        Assert.EndsWith(Path.Combine("MusicSoftwareP1", "drums"), SequencerMode.UserDrumDirectory);
    }

    [Fact]
    public void 表示の切り替え()
    {
        Assert.False(Vm.IsStepView);
        Assert.True(Vm.IsPianoRollView);
        var changed = new List<string?>();
        Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Vm.IsStepView = true;
        Assert.False(Vm.IsPianoRollView);
        Assert.Contains(nameof(SequencerViewModel.IsPianoRollView), changed);
        Vm.IsPianoRollView = true;
        Assert.False(Vm.IsStepView);
        changed.Clear();
        Vm.IsStepView = false; // 同じ値なら通知しない
        Assert.Empty(changed);
    }

    [Fact]
    public void 内蔵ドラムの行_既定キットは音の名前_ほかのキットは括弧付き_元に戻せる()
    {
        Assert.True(Vm.AddDrumRow("ドラム: スタンダード", Sound(36)));
        SequencerTrack kick = Project.Tracks[1];
        Assert.Equal(("キック", true, "ドラム: スタンダード", 36), (kick.Name, kick.IsDrum, kick.InstrumentPreset, kick.StepNote));
        Assert.Equal(1, Vm.Document.SelectedTrackIndex);
        Assert.IsType<DrumPlayer>(Vm.Player.Snapshot.Tracks[1].Synth);

        Assert.True(Vm.AddDrumRow("ドラム: エレクトロ", Sound(38)));
        Assert.Equal("スネア（エレクトロ）", Project.Tracks[2].Name);

        // 頭の文字がない音色名はそのまま括弧に入れる
        Assert.True(Vm.AddDrumRow("その他", Sound(42)));
        Assert.Equal("ハイハット（閉）（その他）", Project.Tracks[3].Name);

        Assert.Equal(4, Vm.Steps.Rows.Count);
        Vm.Undo();
        Assert.Equal(3, Project.Tracks.Count);
        Assert.Throws<ArgumentNullException>(() => Vm.AddDrumRow(null!, Sound(36)));
        Assert.Throws<ArgumentNullException>(() => Vm.AddDrumRow("ドラム: スタンダード", null!));
    }

    [Fact]
    public void 行の追加_トラックの上限を超えない()
    {
        while (Project.Tracks.Count < SequencerProject.MaxTracks)
        {
            Assert.True(Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36)));
        }

        Assert.False(Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36)));
        Assert.Contains("トラックは 16 個までです。", _env.Status.Messages);
    }

    [Fact]
    public void サンプラーのパッドの行()
    {
        Assert.True(Vm.AddSamplerPadRow("サンプラー: 自作 (パッド)", 2));
        SequencerTrack track = Project.Tracks[1];
        Assert.Equal(("自作 パッド3", 38, "サンプラー: 自作 (パッド)"), (track.Name, track.StepNote, track.InstrumentPreset));

        // 決まりに合わない音色名はそのまま名前に使う（頭だけ合う・後ろだけ合う）
        Assert.True(Vm.AddSamplerPadRow("サンプラー: 自作 (鍵盤)", 0));
        Assert.Equal("サンプラー: 自作 (鍵盤) パッド1", Project.Tracks[2].Name);
        Assert.True(Vm.AddSamplerPadRow("別 (パッド)", 15));
        Assert.Equal("別 (パッド) パッド16", Project.Tracks[3].Name);

        Assert.False(Vm.AddSamplerPadRow("サンプラー: 自作 (パッド)", -1));
        Assert.False(Vm.AddSamplerPadRow("サンプラー: 自作 (パッド)", 16));
        Assert.Throws<ArgumentNullException>(() => Vm.AddSamplerPadRow(null!, 0));
    }

    [Fact]
    public void サンプラーのキット一覧_パッドの鳴らし方だけ()
    {
        var factory = new NamedFactory("ピアノ", "サンプラー: A (パッド)", "サンプラー: A (鍵盤)", "B (パッド)");
        Audio.Modes.ModeContext c = _env.CreateContext();
        var context = new Audio.Modes.ModeContext
        {
            Dispatcher = c.Dispatcher,
            Dialogs = c.Dialogs,
            Settings = c.Settings,
            Logger = c.Logger,
            Status = c.Status,
            Navigator = c.Navigator,
            AudioOutput = c.AudioOutput,
            AudioInput = c.AudioInput,
            MidiInput = c.MidiInput,
            SynthesizerFactory = factory,
            PlaylistSink = c.PlaylistSink,
        };
        using var vm = new SequencerViewModel(context, DrumTestUtil.Library(_dir));
        Assert.Equal(new[] { "サンプラー: A (パッド)" }, vm.GetSamplerPadPresets());
    }

    [Fact]
    public void WAVファイルの行_取り込めたものだけ追加し_失敗を知らせる()
    {
        string good = DrumTestUtil.WriteWav(_dir.File("my kick.wav"));
        File.WriteAllText(_dir.File("bad.wav"), "x");
        _env.Dialogs.OpenResults.Enqueue(new[] { good, _dir.File("bad.wav") });
        Vm.AddSoundFileRowsCommand.Execute(null);
        Assert.Equal(2, Project.Tracks.Count);
        SequencerTrack track = Project.Tracks[1];
        Assert.Equal(("my kick", "ドラム音: my kick.wav", 36, true), (track.Name, track.InstrumentPreset, track.StepNote, track.IsDrum));
        Assert.Contains("WAV ファイルとして読めませんでした：bad.wav", _env.Status.Messages);
    }

    [Fact]
    public void WAVファイルの行_選ばなければ何もしない_上限で止める()
    {
        _env.Dialogs.OpenResults.Enqueue(Array.Empty<string>());
        Assert.Equal(0, Vm.AddSoundFileRows());
        Assert.Empty(_env.Status.Messages);

        while (Project.Tracks.Count < SequencerProject.MaxTracks - 1)
        {
            Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36));
        }

        string a = DrumTestUtil.WriteWav(_dir.File("a.wav"));
        string b = DrumTestUtil.WriteWav(_dir.File("b.wav"), value: 0.1f);
        _env.Dialogs.OpenResults.Enqueue(new[] { a, b });
        Assert.Equal(1, Vm.AddSoundFileRows());
        Assert.Contains("トラックは 16 個までです。", _env.Status.Messages);
    }

    [Fact]
    public void 取り込んだ音の行()
    {
        Assert.True(Vm.AddImportedSoundRow("clap.wav"));
        SequencerTrack track = Project.Tracks[1];
        Assert.Equal(("clap", "ドラム音: clap.wav", 36), (track.Name, track.InstrumentPreset, track.StepNote));
        Assert.Throws<ArgumentNullException>(() => Vm.AddImportedSoundRow(null!));
    }

    [Fact]
    public void ピアノロールで開く_トラックを選んで表示を切り替える()
    {
        Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36));
        Vm.Document.SelectedTrackIndex = 0;
        Vm.IsStepView = true;
        Vm.OpenInPianoRoll(Vm.Tracks[1]);
        Assert.Equal(1, Vm.Document.SelectedTrackIndex);
        Assert.False(Vm.IsStepView);

        // 一覧にないトラックは選ばない
        Vm.IsStepView = true;
        Vm.OpenInPianoRoll(new TrackViewModel(new SequencerTrack(), 9, new UndoHistory()));
        Assert.Equal(1, Vm.Document.SelectedTrackIndex);
        Assert.False(Vm.IsStepView);
        Assert.Throws<ArgumentNullException>(() => Vm.OpenInPianoRoll(null!));
    }

    [Fact]
    public void ステップをオンにすると試し弾きし_再生中は鳴らさない()
    {
        Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36));
        var drum = (DrumPlayer)Vm.Player.Snapshot.Tracks[1].Synth;
        Vm.Steps.Toggle(Vm.Steps.Rows[1], 0);
        Assert.Equal(1, drum.ActiveVoices);

        drum.AllNotesOff();
        Vm.TogglePlay();
        Vm.Steps.Toggle(Vm.Steps.Rows[1], 1);
        Assert.Equal(0, drum.ActiveVoices);
        Vm.StopTransport();
    }

    // ───── トラック設定（ドラムにしたときの音色。複数条件網羅） ─────

    [Theory]
    [InlineData(true, false, null, null, "ドラム: スタンダード")]   // 3条件とも成立 → 内蔵キット
    [InlineData(true, false, null, "ベース", "ドラム: スタンダード")] // 既定を選び直した場合も内蔵キット
    [InlineData(false, false, null, null, null)]                      // ドラムにしない
    [InlineData(true, true, null, null, null)]                        // もともとドラム
    [InlineData(true, false, "ピアノ", null, "ピアノ")]               // 音色を選んだ
    public void トラック設定_ドラムにしたとき音色がなければ内蔵キット(bool isDrum, bool wasDrum, string? preset, string? current, string? expected)
    {
        SequencerTrack model = Project.Tracks[0];
        model.IsDrum = wasDrum;
        model.InstrumentPreset = current;
        Vm.ApplyTrackSettings(Vm.Tracks[0], "t", preset, isDrum);
        Assert.Equal(expected, model.InstrumentPreset);
        Assert.Equal(isDrum, model.IsDrum);
    }

    [Fact]
    public void トラック設定_ドラムとシンセを切り替えると楽器を作り直す()
    {
        ISynthesizer first = Vm.Player.Snapshot.Tracks[0].Synth;
        Vm.ApplyTrackSettings(Vm.Tracks[0], "t", "ドラム: エレクトロ", true);
        ISynthesizer drum = Vm.Player.Snapshot.Tracks[0].Synth;
        Assert.IsType<DrumPlayer>(drum);
        Assert.True(((FakeSynth)first).Disposed);

        // 同じ種類なら音色だけ変える
        Vm.ApplyTrackSettings(Vm.Tracks[0], "t", "ドラム: スタンダード", true);
        Assert.Same(drum, Vm.Player.Snapshot.Tracks[0].Synth);
        Assert.Equal("ドラム: スタンダード", drum.PresetName);

        Vm.ApplyTrackSettings(Vm.Tracks[0], "t", "ピアノ", false);
        Assert.IsType<FakeSynth>(Vm.Player.Snapshot.Tracks[0].Synth);
    }

    // ───── 保存・MIDI ─────

    [Fact]
    public void 保存_ステップのノート番号を保ち_範囲外は消す()
    {
        Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36));
        SequencerProject copy = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(Project));
        Assert.Null(copy.Tracks[0].StepNote);
        Assert.Equal(36, copy.Tracks[1].StepNote);

        foreach (int bad in new[] { -1, 128 })
        {
            Project.Tracks[1].StepNote = bad;
            Assert.Null(ProjectSerializer.Deserialize(ProjectSerializer.Serialize(Project)).Tracks[1].StepNote);
        }

        Project.Tracks[1].StepNote = 127;
        Assert.Equal(127, ProjectSerializer.Deserialize(ProjectSerializer.Serialize(Project)).Tracks[1].StepNote);
    }

    [Fact]
    public void MIDI読込_ドラムのチャンネルは内蔵キットで鳴らす()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Name = "ピアノ", Notes = { new NoteEvent(0, 480, 60, 100) } });
        project.Tracks.Add(new SequencerTrack { Name = "ドラム", IsDrum = true, Notes = { new NoteEvent(0, 120, 36, 100) } });
        using var stream = new MemoryStream();
        MidiFileConverter.Export(project, stream);
        stream.Position = 0;
        SequencerProject loaded = MidiFileConverter.Import(stream).Project;
        Assert.Null(loaded.Tracks.Single(t => !t.IsDrum).InstrumentPreset);
        Assert.Equal(DrumLibrary.DefaultKitPreset, loaded.Tracks.Single(t => t.IsDrum).InstrumentPreset);
    }

    [Fact]
    public async Task WAV書出_ドラムの行も音になる()
    {
        Vm.AddDrumRow(DrumLibrary.DefaultKitPreset, Sound(36));
        Vm.Steps.Toggle(Vm.Steps.Rows[1], 0);
        string path = _dir.File("out.wav");
        _env.Dialogs.SaveResults.Enqueue(path);
        Vm.ExportDialogHandler = _ => true;
        Assert.True(await Vm.ExportAudioAsync());
        using var reader = new WaveFileReader(path);
        var buffer = new float[48000 * 2];
        int read = reader.ToSampleProvider().Read(buffer.AsSpan());
        Assert.Contains(buffer.Take(read), v => Math.Abs(v) > 0.2f);
    }

    /// <summary>音色名の一覧を指定できる楽器の作成元</summary>
    private sealed class NamedFactory(params string[] names) : ISynthesizerFactory
    {
        public ISynthesizer Create(string? presetName = null) => new NamedSynth(names);

        private sealed class NamedSynth(string[] names) : ISynthesizer
        {
            public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

            public IReadOnlyList<string> PresetNames => names;

            public string PresetName => names[0];

            public void NoteOn(int note, float velocity)
            {
            }

            public void NoteOff(int note)
            {
            }

            public void AllNotesOff()
            {
            }

            public void SetPitchBend(float semitones)
            {
            }

            public void SetControl(int controller, float value)
            {
            }

            public void LoadPreset(string presetName)
            {
            }

            public int Read(Span<float> buffer)
            {
                buffer.Clear();
                return buffer.Length;
            }

            public void Dispose()
            {
            }
        }
    }
}
