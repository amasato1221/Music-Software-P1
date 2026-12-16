using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecorderViewModel：エフェクト、プリセット、録音一覧、MP3 変換、ファイルへのエフェクト適用のテスト。</summary>
public class ViewModelLibraryTests : ViewModelTestBase
{
    // ── エフェクト ──

    [Fact]
    public void エフェクト_種類を選ぶまで追加できない_追加すると末尾に入り選ばれる()
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.AddEffectCommand.CanExecute(null));
        vm.SelectedEffectType = vm.EffectTypes.Single(t => t.TypeId == "compressor");
        vm.SelectedEffectType = vm.SelectedEffectType;   // 同じ値は何もしない
        Assert.True(vm.AddEffectCommand.CanExecute(null));
        vm.AddEffectCommand.Execute(null);
        Assert.Equal("コンプレッサー", vm.Effects[^1].Name);
        Assert.Same(vm.Effects[^1], vm.SelectedEffect);
    }

    [Fact]
    public void エフェクト_削除_引数がエフェクトでなければ押せない()
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.RemoveEffectCommand.CanExecute(null));
        vm.RemoveEffectCommand.Execute(vm.Effects[0]);
        Assert.Equal(new[] { "リバーブ", "ディレイ" }, vm.Effects.Select(e => e.Name));
    }

    [Fact]
    public void エフェクト_上下に動かすと選択もついてくる_端では動かない()
    {
        using RecorderViewModel vm = Create();
        EffectViewModel reverb = vm.Effects[1];
        vm.SelectedEffect = reverb;
        vm.MoveEffectUpCommand.Execute(reverb);
        Assert.Equal("リバーブ", vm.Effects[0].Name);
        Assert.Equal("リバーブ", vm.SelectedEffect!.Name);
        vm.MoveEffectUpCommand.Execute(vm.Effects[0]);   // 先頭 → 動かない
        Assert.Equal("リバーブ", vm.Effects[0].Name);
        vm.MoveEffectDownCommand.Execute(vm.Effects[0]);
        Assert.Equal(new[] { "ノイズゲート", "リバーブ", "ディレイ" }, vm.Effects.Select(e => e.Name));
        Assert.False(vm.MoveEffectDownCommand.CanExecute("x"));
        Assert.False(vm.MoveEffectUpCommand.CanExecute(null));
    }

    // ── プリセット ──

    [Fact]
    public void プリセット_保存_一覧に入り選ばれる_読み込むと並びが戻る()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = " ボーカル ";
        vm.SavePresetCommand.Execute(null);
        Assert.Equal(BuiltInPresets.Names.Append("ボーカル"), vm.Presets);
        Assert.Equal("ボーカル", vm.SelectedPreset);
        Assert.Contains("保存しました", Env.Status.Messages[^1]);

        vm.RemoveEffectCommand.Execute(vm.Effects[0]);
        vm.LoadPresetCommand.Execute(null);
        Assert.Equal(3, vm.Effects.Count);
        Assert.Contains("読み込みました", Env.Status.Messages[^1]);
    }

    [Fact]
    public void プリセット_名前が使えない_エラー()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = null!;
        Assert.Equal("", vm.PresetName);
        vm.SavePresetCommand.Execute(null);
        Assert.Contains("入力してください", Env.Dialogs.Errors[0].Message);
    }

    [Fact]
    public void プリセット_同名がある_上書きの確認でいいえなら保存しない_はいなら上書き()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        vm.RemoveEffectCommand.Execute(vm.Effects[0]);
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.SavePresetCommand.Execute(null);
        Assert.Equal(3, new EffectPresetStore(Env.Files, Env.PresetFolder).Load("A")!.Effects.Count);
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.SavePresetCommand.Execute(null);
        Assert.Equal(2, new EffectPresetStore(Env.Files, Env.PresetFolder).Load("A")!.Effects.Count);
        Assert.Contains("上書き", Env.Dialogs.Confirms[0]);
    }

    [Fact]
    public void プリセット_書けない_エラー()
    {
        Env.Files.WriteError = new IOException("書けない");
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        Assert.Contains("保存できませんでした", Env.Dialogs.Errors[0].Message);
    }

    [Fact]
    public void プリセット_選ぶと名前欄に入る_選択を外すと名前は残る_選ぶまで読込と削除は押せない()
    {
        using RecorderViewModel vm = Create();
        Assert.False(vm.LoadPresetCommand.CanExecute(null));
        Assert.False(vm.DeletePresetCommand.CanExecute(null));
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        vm.PresetName = "";
        vm.SelectedPreset = null;
        vm.SelectedPreset = "A";
        Assert.Equal("A", vm.PresetName);
        vm.PresetName = "B";
        vm.SelectedPreset = "A";   // 同じ値 → 名前欄は変えない
        Assert.Equal("B", vm.PresetName);
        vm.SelectedPreset = null;   // 選択を外しても名前欄は残す
        Assert.Equal("B", vm.PresetName);
    }

    [Fact]
    public void プリセット_読み込めない_壊れている_エラー()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        File.WriteAllText(Path.Combine(Env.PresetFolder, "A.json"), "壊れ");
        vm.LoadPresetCommand.Execute(null);
        Assert.Contains("読み込めませんでした", Env.Dialogs.Errors[^1].Message);

        Env.Files.ReadError = new IOException("読めない");
        vm.LoadPresetCommand.Execute(null);
        Assert.Equal(2, Env.Dialogs.Errors.Count);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN プリセットを読み込めません"));
    }

    [Fact]
    public void プリセット_削除_確認でいいえなら残す_はいなら消す_消せなければエラー()
    {
        using RecorderViewModel vm = Create();
        vm.PresetName = "A";
        vm.SavePresetCommand.Execute(null);
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.DeletePresetCommand.Execute(null);
        Assert.Equal(BuiltInPresets.Names.Count + 1, vm.Presets.Count);

        Env.Files.DeleteError = new IOException("消せない");
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeletePresetCommand.Execute(null);
        Assert.Contains("削除できませんでした", Env.Dialogs.Errors[0].Message);

        Env.Files.DeleteError = null;
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeletePresetCommand.Execute(null);
        Assert.Equal(BuiltInPresets.Names, vm.Presets);
        Assert.Null(vm.SelectedPreset);
    }

    [Fact]
    public void プリセット_一覧を読めない_警告して空()
    {
        Directory.CreateDirectory(Env.PresetFolder);
        Env.Files.EnumerateError = new UnauthorizedAccessException("拒否");
        using RecorderViewModel vm = Create();
        Assert.Equal(BuiltInPresets.Names, vm.Presets);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("WARN プリセットの一覧"));
    }

    // ── 録音一覧 ──

    [Fact]
    public void 一覧_選ぶと名前欄に拡張子なしで入り_操作できるようになる()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.RefreshRecordingsCommand.Execute(null);
        Assert.False(vm.RenameRecordingCommand.CanExecute(null));
        Assert.False(vm.PlayRecordingCommand.CanExecute(null));
        Select(vm, "a.wav");
        Assert.Equal("a", vm.RenameText);
        Assert.True(vm.RenameRecordingCommand.CanExecute(null));
        Assert.True(vm.DeleteRecordingCommand.CanExecute(null));
        Assert.True(vm.CreateSendMenu()[0].Command.CanExecute(null));
        vm.SelectedRecording = null;
        Assert.False(vm.CreateSendMenu()[0].Command.CanExecute(null));
        Assert.Equal("", vm.RenameText);
        vm.RenameText = null!;
        Assert.Equal("", vm.RenameText);
    }

    [Fact]
    public void 一覧_フォルダの変更_キャンセルなら何もしない_選ぶと一覧が変わる()
    {
        using RecorderViewModel vm = Create();
        vm.ChangeFolderCommand.Execute(null);
        Env.Dialogs.FolderResult = " ";
        vm.ChangeFolderCommand.Execute(null);
        Assert.Equal(Env.RecordingFolder, vm.RecordingFolder);

        string other = Env.Temp.File("別");
        Directory.CreateDirectory(other);
        TestAudio.WriteWav(Path.Combine(other, "x.wav"), new float[10], 48000, 1);
        Env.Dialogs.FolderResult = other;
        vm.ChangeFolderCommand.Execute(null);
        Assert.Equal(other, vm.RecordingFolder);
        Assert.Equal("x.wav", Assert.Single(vm.Recordings).FileName);
    }

    [Fact]
    public void 試聴_出力先のスピーカーがなければメッセージを出して鳴らさない()
    {
        MakeWav("a.wav", 10);
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        Env.Output.IsDeviceOpen = false;
        vm.PlayRecordingCommand.Execute(null);
        Assert.False(vm.IsPreviewPlaying);
        Assert.Empty(Env.Output.Sources);
        Assert.Single(Env.Dialogs.Errors);
    }

    [Fact]
    public void 試聴_再生すると出力に入り_もう一度押すと止まる_最後まで再生すると自動で止まる()
    {
        MakeWav("a.wav", 10);
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.PlayRecordingCommand.Execute(null);
        Assert.True(vm.IsPreviewPlaying);
        Assert.True(Env.Output.Sources.ContainsKey("録音の試聴"));
        vm.PlayRecordingCommand.Execute(null);
        Assert.False(vm.IsPreviewPlaying);
        Assert.Empty(Env.Output.Sources);

        vm.PlayRecordingCommand.Execute(null);
        ISampleProvider source = Env.Output.Sources["録音の試聴"];
        var buffer = new float[1000];
        source.Read(buffer);
        source.Read(buffer);   // 読み終わり → 止まる
        Assert.False(vm.IsPreviewPlaying);
        source.Read(buffer);   // 2回目の終わりは知らせない
        vm.StopPreview();      // 止まっているときに止めても何もしない
    }

    [Fact]
    public void 試聴_開けない_出力に入れられない_エラー()
    {
        string path = MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        File.WriteAllText(path, "壊れ");
        vm.PlayRecordingCommand.Execute(null);
        Assert.Contains("再生できませんでした", Env.Dialogs.Errors[0].Message);

        MakeWav("a.wav");
        Env.Output.AddError = new InvalidOperationException("出力なし");
        vm.PlayRecordingCommand.Execute(null);
        Assert.False(vm.IsPreviewPlaying);
        Assert.Equal(2, Env.Dialogs.Errors.Count);
        File.Delete(path);   // 開いたファイルは閉じている
    }

    [Fact]
    public void 名前の変更_成功_一覧が更新され新しい名前が選ばれる()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.PlayRecordingCommand.Execute(null);
        vm.RenameText = "新しい";
        vm.RenameRecordingCommand.Execute(null);
        Assert.False(vm.IsPreviewPlaying);
        Assert.Equal("新しい.wav", vm.SelectedRecording!.FileName);
        Assert.Contains("名前を変えました", Env.Status.Messages[^1]);
    }

    [Fact]
    public void 名前の変更_使えない名前_移動に失敗_エラー()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.RenameText = "a/b";
        vm.RenameRecordingCommand.Execute(null);
        Assert.Contains("使えません", Env.Dialogs.Errors[0].Message);

        Env.Files.MoveError = new IOException("使用中");
        vm.RenameText = "b";
        vm.RenameRecordingCommand.Execute(null);
        Assert.Contains("名前を変えられませんでした", Env.Dialogs.Errors[1].Message);
    }

    [Fact]
    public void 削除_確認でいいえなら残す_はいならごみ箱へ_失敗ならエラー()
    {
        string path = MakeWav("a.wav");
        MakeWav("b.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        vm.DeleteRecordingCommand.Execute(null);
        Assert.Equal(2, vm.Recordings.Count);
        Assert.Contains("ごみ箱へ移動しますか", Env.Dialogs.Confirms[0]);

        Env.RecycleBin.Error = new NotSupportedException("ごみ箱なし");
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteRecordingCommand.Execute(null);
        Assert.Contains("ごみ箱へ移動できませんでした", Env.Dialogs.Errors[0].Message);

        Env.RecycleBin.Error = null;
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        vm.DeleteRecordingCommand.Execute(null);
        Assert.Equal(new[] { path }, Env.RecycleBin.Moved);
        Assert.Equal("b.wav", Assert.Single(vm.Recordings).FileName);
    }

    [Fact]
    public void 送るメニュー_自分以外の送り先が並び_プレイヤーを選ぶと追加して再生しプレイヤーに切り替える()
    {
        string path = MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        IReadOnlyList<AudioSendMenuItem> menu = vm.CreateSendMenu();
        Assert.Equal(new[] { "プレイヤーで再生", "サンプラーのパッドへ" }, menu.Select(m => m.Label));
        menu[0].Command.Execute(null);
        Assert.Equal(new[] { path }, Env.Sink.Calls[0].Files);
        Assert.True(Env.Sink.Calls[0].PlayNow);
        Assert.Equal(ModeIds.Player, Env.Navigator.CurrentModeId);
    }

    [Fact]
    public void 送るメニュー_サンプラーを選ぶと選んだ録音をサンプラーへ送って切り替える()
    {
        string path = MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.CreateSendMenu()[1].Command.Execute(null);
        AssetReference sent = Assert.Single(Env.SamplerTarget.Loaded);
        Assert.Equal(path, sent.FilePath);
        Assert.Equal("a", sent.Name);
        Assert.Empty(Env.Sink.Calls);
        Assert.Equal("sampler", Env.Navigator.CurrentModeId);
    }

    // ── MP3 ──

    [Theory]
    [InlineData(false, true, true, true)]     // 処理中でない・選択あり・WAV → 押せる
    [InlineData(true, true, true, false)]     // 処理中
    [InlineData(false, false, true, false)]   // 選択なし
    [InlineData(false, true, false, false)]   // MP3 を選んでいる
    public async Task MP3_押せる条件(bool processing, bool selected, bool wav, bool expected)
    {
        MakeWav("a.wav");
        Directory.CreateDirectory(Env.RecordingFolder);
        File.WriteAllText(Path.Combine(Env.RecordingFolder, "b.mp3"), "x");
        using RecorderViewModel vm = Create();
        vm.Activate();
        if (selected)
        {
            Select(vm, wav ? "a.wav" : "b.mp3");
        }

        Task? running = null;
        if (processing)
        {
            Env.Dialogs.OpenResult = new[] { Path.Combine(Env.RecordingFolder, "a.wav") };
            Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
            Env.Dispatcher.Hold = true;
            running = vm.ApplyEffectsToFileAsync();
            Assert.True(vm.IsProcessing);
        }

        Assert.Equal(expected, vm.ConvertToMp3Command.CanExecute(null));
        if (running is not null)
        {
            await running;
        }
    }

    [Fact]
    public async Task MP3_変換すると同じフォルダに保存し一覧に入る_同名があれば番号を付ける()
    {
        string wav = MakeWav("a.wav");
        File.WriteAllText(Path.Combine(Env.RecordingFolder, "a.mp3"), "既存");
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        vm.Activate();
        Select(vm, "a.wav");
        await vm.ConvertToMp3Async();
        Assert.Equal((wav, Path.Combine(Env.RecordingFolder, "a_2.mp3"), 192), Env.Mp3.Calls[0]);
        Assert.Contains(vm.Recordings, r => r.FileName == "a_2.mp3");
        Assert.False(vm.IsProcessing);
        Assert.Equal(100, vm.ProcessingProgress);
        Assert.Contains("MP3 に変換しました", Env.Status.Messages[^1]);
        Assert.Equal(new[] { "MP3 に変換…" }, log.Texts.Take(1));   // 変換は進み具合が分からない（Issue #181）
        Assert.Equal(new[] { "MP3 に変換" }, log.Completed);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task MP3_ボタンからも変換できる()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        vm.ConvertToMp3Command.Execute(null);
        await WaitUntil(() => Env.Mp3.Calls.Count == 1 && !vm.IsProcessing);
    }

    [Fact]
    public async Task MP3_選んでいない_処理中_何もしない()
    {
        using RecorderViewModel vm = Create();
        await vm.ConvertToMp3Async();
        Assert.Empty(Env.Mp3.Calls);
    }

    [Fact]
    public async Task MP3_使えない環境_エラー()
    {
        Env.Mp3.IsAvailable = false;
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        vm.Activate();
        Select(vm, "a.wav");
        Assert.False(vm.IsMp3Available);
        await vm.ConvertToMp3Async();
        Assert.Contains("この環境では MP3", Env.Dialogs.Errors[0].Message);
        Assert.Empty(log.Texts);   // 始めないので出さない
    }

    [Fact]
    public async Task MP3_変換に失敗_エラー()
    {
        Env.Mp3.Error = new InvalidOperationException("エンコーダーなし");
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        vm.Activate();
        Select(vm, "a.wav");
        await vm.ConvertToMp3Async();
        Assert.Contains("MP3 に変換できませんでした", Env.Dialogs.Errors[0].Message);
        Assert.False(vm.IsProcessing);
        Assert.True(log.Showed("MP3 に変換"));
        Assert.Empty(log.Completed);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task MP3_処理中は二重に始めない()
    {
        MakeWav("a.wav");
        using RecorderViewModel vm = Create();
        vm.Activate();
        Select(vm, "a.wav");
        Env.Dialogs.OpenResult = new[] { Path.Combine(Env.RecordingFolder, "a.wav") };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Task running = vm.ApplyEffectsToFileAsync();
        await vm.ConvertToMp3Async();
        await running;
        Assert.Empty(Env.Mp3.Calls);
    }

    // ── ファイルにエフェクトをかける ──

    [Fact]
    public async Task 適用_ファイルを選ばない_保存先を選ばない_何もしない()
    {
        using RecorderViewModel vm = Create();
        await vm.ApplyEffectsToFileAsync();
        Env.Dialogs.OpenResult = new[] { "x.wav" };
        await vm.ApplyEffectsToFileAsync();
        Assert.False(vm.IsProcessing);
        Assert.Empty(Env.Status.Messages);
    }

    [Fact]
    public async Task 適用_今のチェーンをかけて保存_進捗が100になり一覧を更新()
    {
        string src = MakeWav("元.wav", 4800);
        string dest = Path.Combine(Env.RecordingFolder, "元_エフェクト.wav");
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        Env.Dialogs.OpenResult = new[] { src };
        Env.Dialogs.SaveResult = dest;
        await vm.ApplyEffectsToFileAsync();
        Assert.True(File.Exists(dest));
        Assert.Equal(100, vm.ProcessingProgress);
        Assert.Contains("エフェクトをかけて保存しました", Env.Status.Messages[^1]);
        Assert.Contains(vm.Recordings, r => r.FileName == "元_エフェクト.wav");
        Assert.False(vm.IsProcessing);
        Assert.True(vm.ApplyEffectsToFileCommand.CanExecute(null));
        Assert.False(vm.CancelProcessingCommand.CanExecute(null));
        Assert.Contains(log.Texts, t => t.StartsWith("エフェクトの適用 ", StringComparison.Ordinal) && t.EndsWith('%'));
        Assert.Equal(new[] { "エフェクトの適用" }, log.Completed);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task 適用_中止できる_処理中の二重開始は無視()
    {
        string src = MakeWav("元.wav", 48000 * 3);
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        Env.Dialogs.OpenResult = new[] { src };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Env.Dispatcher.Hold = true;   // 進捗を止めておく
        Task running = vm.ApplyEffectsToFileAsync();
        Assert.True(vm.IsProcessing);
        Assert.Contains("エフェクトをかけています", vm.ProcessingText);
        await vm.ApplyEffectsToFileAsync();   // 二重には始めない
        vm.CancelProcessingCommand.Execute(null);
        await running;
        Assert.Equal("エフェクトの適用を中止しました。", Env.Status.Messages[^1]);
        Assert.False(File.Exists(Env.Temp.File("out.wav")));
        vm.CancelProcessingCommand.Execute(null);   // 処理していないときは何もしない（押せない）
        Assert.Empty(log.Completed);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task 適用_失敗_エラー()
    {
        File.WriteAllText(Env.Temp.File("壊れ.wav"), "壊れ");
        using RecorderViewModel vm = Create();
        var log = new TaskLog(Env.Tasks);
        Env.Dialogs.OpenResult = new[] { Env.Temp.File("壊れ.wav") };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        await vm.ApplyEffectsToFileAsync();
        Assert.Contains("エフェクトをかけられませんでした", Env.Dialogs.Errors[0].Message);
        Assert.True(log.Showed("エフェクトの適用"));
        Assert.Empty(log.Completed);
        Assert.Empty(Env.Tasks.Running);
    }

    [Fact]
    public async Task 適用_ボタンから_想定外の例外はログとメッセージ()
    {
        Env.Dialogs.OpenError = new InvalidOperationException("想定外");
        using RecorderViewModel vm = Create();
        vm.ApplyEffectsToFileCommand.Execute(null);
        await WaitUntil(() => Env.Dialogs.Errors.Count == 1);
        Assert.Contains("想定外のエラー", Env.Dialogs.Errors[0].Message);
        Assert.Contains(Env.Logger.Messages, m => m.StartsWith("ERROR 録音・エフェクトで想定外"));
    }

    [Fact]
    public async Task 破棄_処理中なら中止する()
    {
        string src = MakeWav("元.wav", 48000 * 3);
        RecorderViewModel vm = Create();
        Env.Dialogs.OpenResult = new[] { src };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Env.Dispatcher.Hold = true;
        Task running = vm.ApplyEffectsToFileAsync();
        vm.Dispose();
        await running;
        Assert.Equal("エフェクトの適用を中止しました。", Env.Status.Messages[^1]);
    }

    [Fact]
    public async Task 終了_処理中_いいえならfalse_はいなら中止してtrue()
    {
        string src = MakeWav("元.wav", 48000 * 3);
        using RecorderViewModel vm = Create();
        Env.Dialogs.OpenResult = new[] { src };
        Env.Dialogs.SaveResult = Env.Temp.File("out.wav");
        Env.Dispatcher.Hold = true;
        Task running = vm.ApplyEffectsToFileAsync();
        Env.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await vm.CanCloseAsync());
        Env.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await vm.CanCloseAsync());
        await running;
        Assert.False(vm.IsProcessing);
    }

    [Fact]
    public void 音を出すモード_録音の再生を知らせ_止めると再生だけ止まる_表示から外れても再生は続ける()
    {
        MakeWav("a.wav", 10);
        using var module = new RecorderModule(Env.Context, Env.Platform);
        var vm = (RecorderViewModel)module.ViewModel;
        ISoundSourceMode source = module;
        int changed = 0;
        source.SoundingChanged += (_, _) => changed++;
        module.OnActivated();
        Select(vm, "a.wav");

        Assert.False(source.IsSounding);
        source.StopSound();   // 鳴っていなければ何もしない
        Assert.Equal(0, changed);

        vm.PlayRecordingCommand.Execute(null);
        Assert.True(source.IsSounding);
        Assert.Equal(1, changed);

        module.OnDeactivated();   // 今までどおり、録音の再生は表示から外れても続ける（詳細設計書 2.21）
        Assert.True(source.IsSounding);

        source.StopSound();
        Assert.False(source.IsSounding);
        Assert.Empty(Env.Output.Sources);
        Assert.Equal(2, changed);
    }
}
