using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

public sealed class StemToTracksViewModelTests
{
    /// <summary>裏の処理を止めておき、あとで動かす</summary>
    private sealed class HeldBackground
    {
        private readonly List<(Action Action, TaskCompletionSource Done)> _held = new();

        public Task Run(Action action)
        {
            var done = new TaskCompletionSource();
            _held.Add((action, done));
            return done.Task;
        }

        public void Release()
        {
            foreach ((Action action, TaskCompletionSource done) in _held.ToList())
            {
                _held.RemoveAt(0);
                try
                {
                    action();
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            }
        }
    }

    [Fact]
    public void パートごとに_受け取れる方法だけを既定を先頭に並べる()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        Assert.Equal(2, vm.Rows.Count);
        StemTrackRowViewModel drums = vm.Rows[0];
        Assert.Equal((StemKind.Drums, "ドラム", "drums.wav"), (drums.Kind, drums.Name, drums.Path));
        Assert.Equal(["drums", "pitched"], drums.Options.Select(o => o.Id)); // 音声は受け取れないので出ない
        Assert.Same(f.Drums, drums.SelectedConverter);
        Assert.True(drums.IsSelected);
        Assert.Same(f.Pitched, vm.Rows[1].SelectedConverter);
        Assert.Equal("曲", vm.SongName);
        Assert.Equal(GridOption.Default, vm.Grid);
        Assert.Equal(TempoEstimator.DefaultTempo, vm.Tempo);
        Assert.Same(GridOption.All, vm.GridOptions);
    }

    [Fact]
    public void 最初から入っている一覧では_ボーカルは声のままが最初に選ばれる()
    {
        var services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() };
        (StemKind, string)[] stems = [(StemKind.Vocals, "vocals.wav"), (StemKind.Drums, "drums.wav"), (StemKind.Bass, "bass.wav"), (StemKind.Other, "other.wav")];

        // 音声トラックを受け取れる → ボーカルは音声のまま、ほかは採譜
        var f = new ConversionFixture { RegistryOverride = StemTrackConverterRegistry.CreateDefault(services) };
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        using (var vm = f.Create(stems))
        {
            Assert.Equal(["audio", "drum-notes", "bass-notes", "keys-notes"], vm.Rows.Select(r => r.SelectedConverter!.Id));
        }

        // 前回メロディを選んでいれば、それを使う
        f.StemSettings.TrackConverters["Vocals"] = "melody-notes";
        using (var vm = f.Create(stems))
        {
            Assert.Equal("melody-notes", vm.Rows[0].SelectedConverter!.Id);
        }

        // 音声トラックを受け取れない → 前と同じくメロディ
        var notesOnly = new ConversionFixture { RegistryOverride = StemTrackConverterRegistry.CreateDefault(services) };
        using (var vm = notesOnly.Create(stems))
        {
            Assert.Equal("melody-notes", vm.Rows[0].SelectedConverter!.Id);
        }
    }

    [Fact]
    public void 前回選んだ方法とグリッドを使う_使えないものは既定()
    {
        var f = new ConversionFixture();
        f.StemSettings.TrackGridBeats = 0.5;
        f.StemSettings.TrackConverters["Drums"] = "pitched";
        f.StemSettings.TrackConverters["Bass"] = "audio"; // 受け取り先が音声に対応していない
        using var vm = f.Create();
        Assert.Same(f.Pitched, vm.Rows[0].SelectedConverter);
        Assert.Same(f.Pitched, vm.Rows[1].SelectedConverter);
        Assert.Equal(0.5, vm.Grid.Beats);

        f.StemSettings.TrackGridBeats = 0.3; // 選択肢にない
        using var other = f.Create();
        Assert.Equal(GridOption.Default, other.Grid);
    }

    [Fact]
    public void 受け取り先が音声に対応していれば_音声のままも選べる()
    {
        var f = new ConversionFixture();
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        using var vm = f.Create();
        Assert.Contains(f.Audio, vm.Rows[0].Options);
    }

    [Fact]
    public void 選べる方法がなければ_選べない()
    {
        var f = new ConversionFixture();
        f.Sink.Kinds.Clear();
        using var vm = f.Create();
        StemTrackRowViewModel row = vm.Rows[0];
        Assert.Null(row.SelectedConverter);
        Assert.False(row.IsSelected);
        row.IsSelected = true;
        Assert.False(row.IsSelected);
    }

    [Fact]
    public void 行の選択_一覧にない方法やnullは選べない()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        StemTrackRowViewModel row = vm.Rows[0];
        row.SelectedConverter = f.Pitched;
        Assert.Same(f.Pitched, row.SelectedConverter);
        row.SelectedConverter = f.Audio;
        Assert.Same(f.Pitched, row.SelectedConverter);
        row.SelectedConverter = null;
        Assert.Same(f.Pitched, row.SelectedConverter);
        row.IsSelected = false;
        Assert.False(row.IsSelected);
        Assert.Throws<ArgumentNullException>(() => new StemTrackRowViewModel(StemKind.Bass, null!, [], null));
        Assert.Throws<ArgumentNullException>(() => new StemTrackRowViewModel(StemKind.Bass, "a", null!, null));
    }

    [Fact]
    public void テンポは範囲に収める_グリッドのnullは既定()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        vm.Tempo = 10;
        Assert.Equal(20, vm.Tempo);
        vm.Tempo = 400;
        Assert.Equal(300, vm.Tempo);
        vm.Tempo = 97.123;
        Assert.Equal(97.12, vm.Tempo);
        vm.Grid = GridOption.All[0];
        Assert.Equal(0, vm.Grid.Beats);
        vm.Grid = null!;
        Assert.Equal(GridOption.Default, vm.Grid);
    }

    [Fact]
    public async Task シーケンサーへ送ると_トラックを渡してシーケンサーを開き画面を閉じる()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        vm.Tempo = 100;
        int closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        Assert.True(await vm.SendToSequencerAsync());
        TrackImportRequest request = Assert.Single(f.Sink.Requests);
        Assert.Equal(("曲", 100.0), (request.SourceName, request.Tempo));
        Assert.Equal(["ドラム（drums）", "ベース（pitched）"], request.Tracks.Select(t => t.Name));
        Assert.Equal(new StemConversionRequest(StemKind.Drums, "drums.wav", 100, 0.25), f.Drums.Requests.Single());
        Assert.Equal([ModeIds.Sequencer], f.Navigator.Switched);
        Assert.Equal(1, closed);
        Assert.Equal("2 個追加", vm.StatusText);
        Assert.False(vm.IsBusy);
        // 選んだ方法を残す
        Assert.Equal(1, f.SaveCount);
        Assert.Equal("drums", f.StemSettings.TrackConverters["Drums"]);
        Assert.Equal(0.25, f.StemSettings.TrackGridBeats);

        // 同じ条件ならもう一度変換しない（作ったものを使い回す）
        Assert.True(await vm.SendToSequencerAsync());
        Assert.Single(f.Drums.Requests);
        // 条件が変われば変換し直す
        vm.Grid = GridOption.All[1];
        Assert.True(await vm.SendToSequencerAsync());
        Assert.Equal(2, f.Drums.Requests.Count);
    }

    [Fact]
    public async Task 最初の拍の位置から足す拍数を求め_すべてのパートに同じ値を渡す()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        vm.Tempo = 120;
        vm.FirstBeatSeconds = 0.1254;
        Assert.Equal(0.125, vm.FirstBeatSeconds); // 小数第3位に丸める
        Assert.Equal(0.75, vm.LeadInBeats, 9);
        vm.FirstBeatSeconds = -1;
        Assert.Equal(0, vm.FirstBeatSeconds);     // 負は 0
        vm.FirstBeatSeconds = 0.125;

        Assert.True(await vm.SendToSequencerAsync());
        Assert.Equal(0.75, f.Drums.Requests.Single().LeadInBeats, 9);
        Assert.Equal(0.75, f.Pitched.Requests.Single().LeadInBeats, 9);
    }

    [Fact]
    public async Task 元のパートの大きさの比をMIDIのトラックの音量にする_同じパートは一度だけ測る()
    {
        var f = new ConversionFixture();
        var reads = new List<(string Path, int Rate)>();
        f.ReadMono = (path, rate, _) =>
        {
            reads.Add((path, rate));
            return Enumerable.Repeat(path == "drums.wav" ? 0.4f : 0.1f, 100).ToArray();
        };
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        using var vm = f.Create((StemKind.Drums, "drums.wav"), (StemKind.Bass, "bass.wav"), (StemKind.Vocals, "vocals.wav"));
        vm.Rows[2].SelectedConverter = f.Audio;
        Assert.True(await vm.SendToSequencerAsync());

        TrackImportRequest request = f.Sink.Requests.Single();
        Assert.Equal(0.8, ((NoteTrackImport)request.Tracks[0]).Volume);   // いちばん大きい
        Assert.Equal(0.2, ((NoteTrackImport)request.Tracks[1]).Volume);   // 1/4
        Assert.IsType<AudioTrackImport>(request.Tracks[2]);                // 音声のままは元の大きさのまま
        Assert.Equal(3, reads.Count(r => r.Rate == TrackLevels.SampleRate));

        // もう一度送っても測り直さない
        Assert.True(await vm.SendToSequencerAsync());
        Assert.Equal(3, reads.Count(r => r.Rate == TrackLevels.SampleRate));
    }

    [Fact]
    public async Task 元のパートを重ねる_MIDIにしたパートだけ同じ位置に_設定に残す()
    {
        var f = new ConversionFixture();
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        using (var vm = f.Create((StemKind.Drums, "drums.wav"), (StemKind.Vocals, "vocals.wav")))
        {
            Assert.True(vm.CanIncludeOriginal);
            Assert.False(vm.IncludeOriginal); // 最初はオフ
            vm.IncludeOriginal = true;
            vm.Rows[1].SelectedConverter = f.Audio;
            vm.Tempo = 120;
            vm.FirstBeatSeconds = 0.125;
            Assert.True(await vm.SendToSequencerAsync());

            TrackImportRequest request = f.Sink.Requests.Single();
            Assert.Equal(["ドラム（drums）", "ボーカル（audio）", "ドラム（原曲）"], request.Tracks.Select(t => t.Name));
            var original = Assert.IsType<AudioTrackImport>(request.Tracks[2]);
            Assert.Equal(("drums.wav", 0.75), (original.FilePath, original.StartBeat));
            Assert.True(f.StemSettings.TrackIncludeOriginal);
        }

        // 次に開いたときも残っている
        using (var vm = f.Create((StemKind.Drums, "drums.wav")))
        {
            Assert.True(vm.IncludeOriginal);
            vm.IncludeOriginal = false;
            Assert.False(vm.IncludeOriginal);
        }
    }

    [Fact]
    public void 音声を受け取れない受け取り先では重ねられない()
    {
        var f = new ConversionFixture();
        f.StemSettings.TrackIncludeOriginal = true; // 前回オンでも
        using var vm = f.Create();
        Assert.False(vm.CanIncludeOriginal);
        Assert.False(vm.IncludeOriginal);
        vm.IncludeOriginal = true;
        Assert.False(vm.IncludeOriginal);
    }

    [Fact]
    public async Task 選んだパートだけを送る_何も選ばなければ知らせる()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        vm.Rows[0].IsSelected = false;
        Assert.True(await vm.SendToSequencerAsync());
        Assert.Empty(f.Drums.Requests);

        vm.Rows[1].IsSelected = false;
        Assert.False(await vm.SendToSequencerAsync());
        Assert.Equal("変換するパートを選んでください。", vm.StatusText);
        Assert.Single(f.Sink.Requests);
    }

    [Theory]
    // AI を使う方法を選んでいるか, ランタイムに問題があるか, 送れるか
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    public async Task AIを使う方法のときだけ_Visual_Cpp_ランタイムを確かめる(bool usesAi, bool problem, bool sent)
    {
        var f = new ConversionFixture { RuntimeProblem = problem ? "古い版です" : null };
        using var vm = f.Create();
        vm.Rows[0].SelectedConverter = usesAi ? f.Pitched : f.Drums;
        vm.Rows[1].IsSelected = false;
        Assert.Equal(sent, await vm.SendToSequencerAsync());
        Assert.Equal(sent, f.Sink.Requests.Count == 1);
        if (!sent)
        {
            Assert.Equal(["古い版です"], f.Dialogs.Errors);
            Assert.Equal("Visual C++ ランタイムの更新が必要です。", vm.StatusText);
            Assert.Contains(f.Logger.Messages, e => e.Contains("古い版です"));
        }
    }

    [Fact]
    public async Task 受け取り先が追加できなければ知らせる()
    {
        var f = new ConversionFixture();
        f.Sink.Result = new TrackImportResult(0, 2, "上限です");
        using var vm = f.Create();
        Assert.False(await vm.SendToSequencerAsync());
        Assert.Equal(["上限です"], f.Dialogs.Errors);
        Assert.Empty(f.Navigator.Switched);
        Assert.Equal(0, f.SaveCount);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(FormatException))]
    public async Task 変換に失敗したら知らせる(Type exceptionType)
    {
        var f = new ConversionFixture();
        f.Drums.Throw = (Exception)Activator.CreateInstance(exceptionType, "読めません")!;
        using var vm = f.Create();
        Assert.False(await vm.SendToSequencerAsync());
        Assert.Equal([FailureExplainer.Compose("変換できませんでした。", f.Drums.Throw)], f.Dialogs.Errors);
        Assert.Equal("変換できませんでした。", vm.StatusText);
        Assert.Empty(f.Sink.Requests);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task 思わぬ例外はそのまま投げる()
    {
        var f = new ConversionFixture();
        f.Drums.Throw = new InvalidOperationException("バグ");
        using var vm = f.Create();
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.SendToSequencerAsync());
    }

    [Fact]
    public async Task 変換を中止できる_処理中はボタンが押せない()
    {
        var f = new ConversionFixture();
        var held = new HeldBackground();
        f.Background = held.Run;
        f.Drums.OnConvert = token => token.ThrowIfCancellationRequested();
        using var vm = f.Create();
        Assert.False(vm.CancelCommand.CanExecute(null));
        Task<bool> sending = vm.SendToSequencerAsync();
        Assert.True(vm.IsBusy);
        Assert.False(vm.SendCommand.CanExecute(null));
        Assert.False(vm.SaveMidiCommand.CanExecute(null));
        Assert.False(vm.EstimateTempoCommand.CanExecute(null));
        Assert.True(vm.CancelCommand.CanExecute(null));

        // 処理中に押しても何もしない
        Assert.False(await vm.SendToSequencerAsync());
        Assert.False(await vm.SaveMidiAsync());
        Assert.False(await vm.EstimateTempoAsync());
        Assert.Equal("変換しています…", vm.StatusText);

        vm.CancelCommand.Execute(null);
        held.Release();
        Assert.False(await sending);
        Assert.Equal("変換を中止しました。", vm.StatusText);
        Assert.False(vm.IsBusy);
        Assert.True(vm.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task 進み具合と状態を知らせる()
    {
        var f = new ConversionFixture();
        using var vm = f.Create();
        var statuses = new List<string>();
        var progress = new List<double>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.StatusText))
            {
                statuses.Add(vm.StatusText);
            }
            else if (e.PropertyName == nameof(vm.ProgressPercent))
            {
                progress.Add(vm.ProgressPercent);
            }
        };

        await vm.SendToSequencerAsync();
        Assert.Contains("ドラムを変換しています…（1/2）", statuses);
        Assert.Contains("ベースを変換しています…（2/2）", statuses);
        Assert.Contains(50.0, progress);
        Assert.Contains(100.0, progress);
    }

    [Fact]
    public async Task コマンドから動かせる()
    {
        var f = new ConversionFixture();
        f.Dialogs.SaveResult = "out.mid";
        using var vm = f.Create();
        vm.SendCommand.Execute(null);
        vm.SaveMidiCommand.Execute(null);
        vm.EstimateTempoCommand.Execute(null);
        await Task.Yield();
        Assert.Single(f.Sink.Requests);
        Assert.True(f.Written.ContainsKey("out.mid"));
    }

    [Fact]
    public async Task MIDIに保存する_音声のままのパートは入れない()
    {
        var f = new ConversionFixture();
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        f.Dialogs.SaveResult = "out.mid";
        using var vm = f.Create();
        vm.Rows[1].SelectedConverter = f.Audio;
        Assert.True(await vm.SaveMidiAsync());
        Assert.Empty(f.Audio.Requests);
        byte[] bytes = f.Written["out.mid"];
        Assert.Equal("MThd", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(2, bytes[11]); // テンポのトラック＋ドラム
        Assert.Equal("MIDI ファイルに保存しました：out.mid", vm.StatusText);
        Assert.Equal(["MIDI ファイルに保存しました：out.mid"], f.Status.Messages);
        Assert.Equal(1, f.SaveCount);
        Assert.Empty(f.Sink.Requests);
    }

    [Fact]
    public async Task MIDIにするパートがなければ知らせる()
    {
        var f = new ConversionFixture();
        f.Sink.Kinds.Add(TrackImportKind.Audio);
        using var vm = f.Create();
        vm.Rows[0].SelectedConverter = f.Audio;
        vm.Rows[1].SelectedConverter = f.Audio;
        Assert.False(await vm.SaveMidiAsync());
        Assert.Equal("MIDI にするパートがありません（「音声のまま」は MIDI に保存できません）。", vm.StatusText);
    }

    [Fact]
    public async Task MIDIの保存_ランタイム不足_キャンセル_変換失敗_書き込み失敗()
    {
        var f = new ConversionFixture { RuntimeProblem = "古い" };
        f.Dialogs.SaveResult = "out.mid";
        using var vm = f.Create();
        vm.Rows[0].IsSelected = false; // AI を使う方法（pitched）だけ
        Assert.False(await vm.SaveMidiAsync());
        Assert.Equal(["古い"], f.Dialogs.Errors);

        f.RuntimeProblem = null;
        f.Dialogs.SaveResult = null; // 保存先を選ばなかった
        Assert.False(await vm.SaveMidiAsync());
        Assert.Empty(f.Pitched.Requests);

        f.Dialogs.SaveResult = "out.mid";
        f.Pitched.Throw = new IOException("読めない");
        Assert.False(await vm.SaveMidiAsync());
        Assert.Empty(f.Written);

        f.Pitched.Throw = null;
        f.OpenWriteThrows = new UnauthorizedAccessException("書けない");
        Assert.False(await vm.SaveMidiAsync());
        Assert.Equal("保存できませんでした。", vm.StatusText);
        Assert.Equal(FailureExplainer.Compose("MIDI ファイルを保存できませんでした。", f.OpenWriteThrows), f.Dialogs.Errors[^1]);

        f.OpenWriteThrows = new IOException("いっぱい");
        Assert.False(await vm.SaveMidiAsync());
        Assert.Equal(0, f.SaveCount);
    }

    [Fact]
    public async Task テンポをドラムのパートから推定する()
    {
        var f = new ConversionFixture();
        var (audio, _) = DrumSynth.EightBeat(100, 4);
        string? readPath = null;
        int readRate = 0;
        f.ReadMono = (path, rate, _) =>
        {
            (readPath, readRate) = (path, rate);
            return StemAudioResampler(audio, rate);
        };
        using var vm = f.Create((StemKind.Bass, "bass.wav"), (StemKind.Drums, "drums.wav"));
        Assert.True(await vm.EstimateTempoAsync());
        Assert.Equal(("drums.wav", StemToTracksViewModel.TempoSampleRate), (readPath, readRate));
        Assert.Equal(100, vm.Tempo, 0.1);
        Assert.Equal(0.25, vm.FirstBeatSeconds, 0.02); // 合成した 8 ビートは 0.25 秒から始まる
        Assert.Equal($"テンポを {vm.Tempo:0.##}、最初の拍を {vm.FirstBeatSeconds:0.###} 秒と推定しました（違っていたら直してください）。", vm.StatusText);
    }

    /// <summary>44.1kHz の合成音を 1/2 に間引く（テスト用の簡易な変換）</summary>
    private static float[] StemAudioResampler(float[] audio, int rate) =>
        rate == 22050 ? audio.Where((_, i) => i % 2 == 0).ToArray() : audio;

    [Fact]
    public async Task ドラムがなければ最初のパートから推定する_パートがなければ推定しない()
    {
        var f = new ConversionFixture();
        string? readPath = null;
        f.ReadMono = (path, _, _) =>
        {
            readPath = path;
            return new float[100];
        };
        using var vm = f.Create((StemKind.Vocals, "vocals.wav"), (StemKind.Bass, "bass.wav"));
        Assert.True(await vm.EstimateTempoAsync());
        Assert.Equal("vocals.wav", readPath);
        Assert.Equal(TempoEstimator.DefaultTempo, vm.Tempo);

        var empty = new StemToTracksViewModel(f.Context, new StemTrackConversionOptions
        {
            Stems = [],
            SongName = "曲",
            Registry = f.Registry(),
            Services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() },
            Settings = new StemSeparationSettings(),
        });
        Assert.False(empty.EstimateTempoCommand.CanExecute(null));
        Assert.False(await empty.EstimateTempoAsync());
        empty.SaveChoices(); // 既定の保存処理（何もしない）
        empty.Dispose();
    }

    [Fact]
    public async Task テンポの推定に失敗_中止()
    {
        var f = new ConversionFixture { ReadMono = (_, _, _) => throw new FormatException("壊れている") };
        using var vm = f.Create();
        Assert.False(await vm.EstimateTempoAsync());
        Assert.Equal("テンポを推定できませんでした。", vm.StatusText);
        Assert.Contains(f.Logger.Messages, e => e.Contains("テンポを推定できませんでした"));

        var held = new HeldBackground();
        f.Background = held.Run;
        f.ReadMono = (_, _, token) =>
        {
            token.ThrowIfCancellationRequested();
            return [];
        };
        using var other = f.Create();
        Task<bool> estimating = other.EstimateTempoAsync();
        other.CancelCommand.Execute(null);
        held.Release();
        Assert.False(await estimating);
        Assert.Equal("テンポの推定を中止しました。", other.StatusText);
    }

    [Fact]
    public async Task 閉じると処理を中止する()
    {
        var f = new ConversionFixture();
        var held = new HeldBackground();
        f.Background = held.Run;
        f.Drums.OnConvert = token => token.ThrowIfCancellationRequested();
        var vm = f.Create();
        Task<bool> sending = vm.SendToSequencerAsync();
        vm.Dispose();
        vm.Dispose(); // 2回目も問題ない
        held.Release();
        Assert.False(await sending);
    }

    [Fact]
    public void 引数の確認()
    {
        var f = new ConversionFixture();
        Assert.Throws<ArgumentNullException>(() => new StemToTracksViewModel(null!, new StemTrackConversionOptions
        {
            Stems = [],
            SongName = "a",
            Registry = new(),
            Services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() },
            Settings = new(),
        }));
        Assert.Throws<ArgumentNullException>(() => new StemToTracksViewModel(f.Context, null!));
    }
}
