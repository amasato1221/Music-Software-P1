using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Platform;
using MusicSoftware.Recorder.Processing;
using MusicSoftware.Recorder.Recording;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>
/// 例外の種類で分ける条件（catch (Exception ex) when (ex is A or B …)）の条件網羅・複数条件網羅。
/// 想定内の種類はメッセージを出して続け、想定外の種類は呼び出し元へ伝わる（共通基盤がログとメッセージを出す）ことを確かめる。
/// </summary>
public class ExceptionFilterTests : ViewModelTestBase
{
    public static TheoryData<Exception, bool> FileErrors => new()
    {
        { new IOException("IO"), true },
        { new UnauthorizedAccessException("拒否"), true },
        { new InvalidOperationException("想定外"), false },
    };

    public static TheoryData<Exception, bool> RecordStartErrors => new()
    {
        { new IOException("IO"), true },
        { new UnauthorizedAccessException("拒否"), true },
        { new ArgumentException("引数"), true },
        { new NotSupportedException("非対応"), true },
        { new InvalidOperationException("想定外"), false },
    };

    public static TheoryData<Exception, bool> RecycleErrors => new()
    {
        { new IOException("IO"), true },
        { new UnauthorizedAccessException("拒否"), true },
        { new NotSupportedException("非対応"), true },
        { new InvalidOperationException("想定外"), false },
    };

    [Theory]
    [MemberData(nameof(RecordStartErrors))]
    public void 録音開始の失敗(Exception error, bool handled)
    {
        Env.Files.CreateError = error;
        using RecorderViewModel vm = Create();
        if (handled)
        {
            vm.RecordCommand.Execute(null);
            Assert.Single(Env.Dialogs.Errors);
        }
        else
        {
            Assert.Same(error, Assert.Throws(error.GetType(), () => vm.RecordCommand.Execute(null)));
        }
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void プリセット一覧の失敗(Exception error, bool handled)
    {
        Directory.CreateDirectory(Env.PresetFolder);
        Env.Files.EnumerateError = error;
        if (handled)
        {
            using RecorderViewModel vm = Create();
            Assert.Equal(BuiltInPresets.Names, vm.Presets);
        }
        else
        {
            Assert.Throws(error.GetType(), () => Create());
        }
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void プリセット保存の失敗(Exception error, bool handled)
    {
        Env.Files.WriteError = error;
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        AssertHandled(handled, error, () => vm.SavePresetCommand.Execute(null));
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void プリセット読み込みの失敗(Exception error, bool handled)
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        Env.Files.ReadError = error;
        AssertHandled(handled, error, () => vm.LoadPresetCommand.Execute(null));
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void プリセット削除の失敗(Exception error, bool handled)
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        Env.Files.DeleteError = error;
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        AssertHandled(handled, error, () => vm.DeletePresetCommand.Execute(null));
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void 録音一覧の失敗(Exception error, bool handled)
    {
        Directory.CreateDirectory(Env.RecordingFolder);
        using RecorderViewModel vm = Create();
        Env.Files.EnumerateError = error;
        if (handled)
        {
            vm.RefreshRecordingsCommand.Execute(null);
            Assert.Equal("録音フォルダを読めませんでした。", Env.Status.Messages[^1]);
        }
        else
        {
            Assert.Throws(error.GetType(), () => vm.RefreshRecordingsCommand.Execute(null));
        }
    }

    [Theory]
    [MemberData(nameof(FileErrors))]
    public void 名前の変更の失敗(Exception error, bool handled)
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.RenameText = "b";
        Env.Files.MoveError = error;
        AssertHandled(handled, error, () => vm.RenameRecordingCommand.Execute(null));
    }

    [Theory]
    [MemberData(nameof(RecycleErrors))]
    public void ごみ箱への移動の失敗(Exception error, bool handled)
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        Env.RecycleBin.Error = error;
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        AssertHandled(handled, error, () => vm.DeleteRecordingCommand.Execute(null));
    }

    [Fact]
    public async Task 録音の書き込み_どんな例外でも受け止めて停止まで続ける()
    {
        Env.Files.WrapStream = s => new LimitedStream(s, 1000, new InvalidOperationException("想定外"));
        using var session = new RecordingSession(Env.Files);
        session.Start(Env.Temp.File("x.wav"), new RecordingFormat(48000, 16, 1), 1);
        session.Write(new float[2000]);
        await session.StopAsync();
        Assert.IsType<InvalidOperationException>(session.Failure);
    }

    [Fact]
    public void ファイル処理の後始末_どんな例外でも元の例外を優先する()
    {
        string src = Env.Temp.File("元.wav");
        TestAudio.WriteWav(src, new float[48000], 48000, 1);
        Env.Files.WrapStream = s => new LimitedStream(s, 1000, new IOException("いっぱい"));
        Env.Files.DeleteError = new InvalidOperationException("想定外");
        var p = new FileEffectProcessor(new WaveFileOpener(), Env.Files);
        Assert.Throws<IOException>(() => p.Process(src, Env.Temp.File("out.wav"), new List<EffectState>(), 16, null, default));
    }

    [Fact]
    public void WAVの長さ_どんな理由で読めなくてもnull()
    {
        var opener = new WaveFileOpener();
        Assert.Null(opener.TryGetDuration(Env.Temp.Path));   // フォルダ
        Assert.Null(opener.TryGetDuration(""));               // 空のパス
    }

    private void AssertHandled(bool handled, Exception error, Action action)
    {
        if (handled)
        {
            action();
            Assert.Single(Env.Dialogs.Errors);
        }
        else
        {
            Assert.Same(error, Assert.Throws(error.GetType(), action));
        }
    }
}
