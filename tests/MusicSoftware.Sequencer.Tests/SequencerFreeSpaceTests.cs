using MusicSoftware.Core.DataStorage;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// シーケンサーの音声の録音・書き出しの空き容量の確認と見張り（Issue #183、データと容量テスト仕様書 3.13）。
/// 48000Hz・テンポ 120 なので、入力 1 フレーム＝0.02 ティック（50 フレーム＝1 ティック）。
/// </summary>
public sealed class SequencerFreeSpaceTests : IDisposable
{
    private const long MB = FreeSpaceCheck.MB;
    private static readonly DateTime Now = new(2026, 12, 16, 9, 0, 0);
    private readonly TestEnvironment _env = new();
    private readonly TempDir _dir = new();
    private readonly SequencerSettings _settings = new();
    private readonly SequencerDocument _doc = new();
    private readonly TransportClock _clock = new();
    private readonly SequencerTrack _audio = new() { Name = "歌", Kind = TrackKind.Audio };
    private long _position;
    private int _stopRequests;
    private AudioRecordingViewModel? _vm;
    private SequencerViewModel? _sequencer;

    public SequencerFreeSpaceTests()
    {
        _doc.Project.Tracks.Add(_audio);
    }

    private AudioRecordingViewModel Vm
    {
        get
        {
            if (_vm is null)
            {
                _vm = new AudioRecordingViewModel(_env.CreateContext(), _settings, _doc, _clock, () => _position, () => new AudioClipLibrary(), () =>
                {
                    _stopRequests++;
                    _vm!.Finish();
                }, now: () => Now, defaultFolder: _dir.Path);
                _vm.SetArmed(_audio, true);
            }

            return _vm;
        }
    }

    public void Dispose()
    {
        _vm?.Dispose();
        _sequencer?.Dispose();
        _dir.Dispose();
    }

    /// <summary>位置を進めてから、その分の入力を渡す（モノラル）。</summary>
    private void Feed(int frames)
    {
        _position += (long)Math.Round(frames * _clock.TicksPerSample);
        _env.Input.Raise(new float[frames]);
    }

    // ── 音声の録音 ──

    [Fact]
    public void 録音_足りないおそれがあり_いいえなら始めず入力を閉じる()
    {
        _env.FreeSpace.Free = 100 * MB;
        _ = Vm;

        Assert.False(Vm.Start(0, null));

        Assert.False(Vm.IsRecording);
        string message = Assert.Single(_env.Dialogs.Confirms);
        Assert.Contains("音声の録音（10 分）に使う量（目安）：82.4 MB", message);   // 600 秒 × 48000 × 1ch × 3 バイト
        Assert.Equal(Path.Combine(_dir.Path, "録音_20261216_090000.wav"), _env.FreeSpace.Paths[0]);
        Assert.Equal(1, _env.Input.StopCount);
        Assert.False(File.Exists(_env.FreeSpace.Paths[0]));
    }

    [Fact]
    public void 録音_終わりの位置があればその長さで見積もり_はいなら始める()
    {
        _env.FreeSpace.Free = 100 * MB;
        _env.Dialogs.ConfirmResults.Enqueue(true);
        _ = Vm;

        Assert.True(Vm.Start(0, 96));   // 96 ティック＝4800 フレーム＝0.1 秒

        string message = Assert.Single(_env.Dialogs.Confirms);
        Assert.Contains("音声の録音に使う量（目安）：14.1 KB", message);   // 4800 × 3 バイト
        Assert.True(Vm.IsRecording);
    }

    [Fact]
    public void 録音_足りるときは尋ねない()
    {
        _env.FreeSpace.Free = 10_000 * MB;
        _ = Vm;

        Assert.True(Vm.Start(0, null));

        Assert.Empty(_env.Dialogs.Confirms);
    }

    [Fact]
    public void 録音中_少なくなったら知らせ_ほとんど無くなったら止めて置く()
    {
        _ = Vm;
        Assert.True(Vm.Start(0, null));   // 空きが分からないので尋ねない

        _env.FreeSpace.Free = 120 * MB;   // 止める 100 MB ＋ 5 分（約 41 MB）以下
        Feed(4800);
        Vm.RefreshLevel();
        Assert.Contains(_env.Status.Messages, m => m.Contains("音声の録音はあと約"));

        Feed(48000);                       // 1 秒しかたっていないので調べない
        _env.FreeSpace.Free = 50 * MB;
        Vm.RefreshLevel();
        Assert.True(Vm.IsRecording);

        Feed(48000 * 5);
        Vm.RefreshLevel();
        Assert.False(Vm.IsRecording);
        Assert.Equal(1, _stopRequests);
        Assert.Contains("音声の録音を止めて、そこまでを保存しました", Assert.Single(_env.Dialogs.Errors));
        Assert.Single(_audio.Clips);
    }

    [Fact]
    public void 録音中でなければ見張らない()
    {
        _env.FreeSpace.Free = 1;
        _ = Vm;

        Vm.RefreshLevel();

        Assert.Empty(_env.FreeSpace.Paths);
    }

    // ── 書き出し ──

    private SequencerViewModel Sequencer => _sequencer ??= new SequencerViewModel(_env.CreateContext());

    private static ExportOptions Options(ExportScope scope, int rate = 48000) =>
        new(AudioFormat.Wav16, 192, false, scope, null) { SampleRate = rate, TailSeconds = 0 };

    private void AddNotes(int tracks)
    {
        for (int i = 1; i < tracks; i++)
        {
            Sequencer.AddTrackCommand.Execute(null);
        }

        foreach (SequencerTrack track in Sequencer.Document.Project.Tracks)
        {
            // 4 拍＝2 秒（テンポ 120）
            Sequencer.Document.History.Execute(new AddNotesCommand(track, new[] { new NoteEvent(0, 1920, 60, 100) }));
        }
    }

    [Fact]
    public void 書き出し_ミックスはファイル1つと一時ファイルの分を保存先のフォルダで確かめる()
    {
        AddNotes(1);
        _env.FreeSpace.Free = 1 * MB;
        string target = _dir.File("a.wav");

        Assert.False(Sequencer.ConfirmExportSpace(Options(ExportScope.Mix), target));

        Assert.Equal(_dir.Path, _env.FreeSpace.Paths[0]);
        string message = Assert.Single(_env.Dialogs.Confirms);
        Assert.Contains("書き出しに使う量（目安）：1.5 MB", message);   // 2 秒 × 2 ファイル × 48000 × 2ch × 4 バイト
    }

    [Fact]
    public void 書き出し_ステムはトラックの数と一時ファイルの分を選んだフォルダで確かめる_はいなら進む()
    {
        AddNotes(2);
        _env.FreeSpace.Free = 1 * MB;
        _env.Dialogs.ConfirmResults.Enqueue(true);

        Assert.True(Sequencer.ConfirmExportSpace(Options(ExportScope.Stems, 44100), _dir.Path));

        Assert.Equal(_dir.Path, _env.FreeSpace.Paths[0]);
        Assert.Contains("書き出しに使う量（目安）：2.2 MB", Assert.Single(_env.Dialogs.Confirms));   // 44.1kHz でも 48kHz で見積もる（3 ファイル）
    }

    [Fact]
    public void 書き出し_足りるときは尋ねない()
    {
        AddNotes(1);
        _env.FreeSpace.Free = 10_000 * MB;

        Assert.True(Sequencer.ConfirmExportSpace(Options(ExportScope.Mix), _dir.File("a.wav")));
        Assert.Empty(_env.Dialogs.Confirms);
    }

    [Fact]
    public async Task 書き出し_いいえなら書き出さない()
    {
        AddNotes(1);
        _env.FreeSpace.Free = 1 * MB;
        Sequencer.ExportDialogHandler = _ => true;
        _env.Dialogs.SaveResults.Enqueue(_dir.File("a.wav"));

        Assert.False(await Sequencer.ExportAudioAsync());

        Assert.False(File.Exists(_dir.File("a.wav")));
        Assert.False(Sequencer.IsExporting);
    }
}
