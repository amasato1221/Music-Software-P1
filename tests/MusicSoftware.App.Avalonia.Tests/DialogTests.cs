using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Changelog;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Core.Settings;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Shared.Avalonia.Services;

namespace MusicSoftware.App.Avalonia.Tests;

public class DialogTests
{
    [Fact]
    public void 設定でOKなら反映しキャンセルなら変えない() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Task task = f.Window.OpenSettingsAsync();
        ShellFixture.Click(f.Dialog<SettingsWindow>(), "CancelButton");
        Assert.True(task.IsCompleted);
        Assert.Single(f.Rig.Output.Started);

        // 出力・MIDI・受け取る版を変えて OK
        task = f.Window.OpenSettingsAsync();
        SettingsWindow dialog = f.Dialog<SettingsWindow>();
        var vm = (SettingsViewModel)dialog.DataContext!;
        vm.SelectedOutput = vm.OutputDevices.First(d => d.Id == "hp");
        vm.SelectedMidi = vm.MidiDevices.First(d => d.Id == "キーボード");
        vm.UpdateChannel = vm.UpdateChannels.First(c => c.Value == UpdateChannel.Developer);
        ShellFixture.Click(dialog, "OkButton");
        Assert.True(task.IsCompleted);
        Assert.Equal("hp", f.Rig.Output.Started[^1]);
        Assert.Equal("キーボード", f.Rig.Midi.Opened[^1]);
        Assert.Equal("hp", f.Shell.AppSettings.OutputDeviceId);

        // 何も変えずに OK
        int started = f.Rig.Output.Started.Count;
        task = f.Window.OpenSettingsAsync();
        ShellFixture.Click(f.Dialog<SettingsWindow>(), "OkButton");
        Assert.True(task.IsCompleted);
        Assert.Equal(started, f.Rig.Output.Started.Count);
    });

    [Fact]
    public void 設定のデータと容量_設定画面の上に開き_種類ごとの行を出す() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Task task = f.Window.OpenSettingsAsync();
        SettingsWindow settings = f.Dialog<SettingsWindow>();
        var vm = (SettingsViewModel)settings.DataContext!;
        Assert.True(vm.OpenDataStorageCommand.CanExecute(null));
        Assert.NotNull(settings.FindControl<Button>("DataStorageButton"));

        vm.OpenDataStorageCommand.Execute(null);
        Ui.Flush();
        DataStorageWindow data = settings.OwnedWindows.OfType<DataStorageWindow>().Single();
        var dataVm = (DataStorageViewModel)data.DataContext!;
        Assert.Equal(8, dataVm.Rows.Count);
        Assert.Equal(8, data.FindControl<ItemsControl>("RowList")!.ItemCount);
        ShellFixture.Click(data, "CloseButton");
        Assert.Empty(settings.OwnedWindows.OfType<DataStorageWindow>());

        ShellFixture.Click(settings, "CancelButton");
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void 設定でデバイスを読めない_開けないときは知らせる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Rig.Output.ListError = new InvalidOperationException("一覧なし");
        f.Rig.Midi.ListError = new InvalidOperationException("一覧なし");
        Task task = f.Window.OpenSettingsAsync();
        SettingsWindow dialog = f.Dialog<SettingsWindow>();
        Assert.Contains("W デバイスの一覧を取得できませんでした", f.Rig.Logger.Lines);
        var vm = (SettingsViewModel)dialog.DataContext!;
        vm.BufferMs = vm.BufferChoices.First(b => b != vm.BufferMs);
        f.Rig.Output.StartError = new InvalidOperationException("開けない");
        ShellFixture.Click(dialog, "OkButton");
        MessageWindow warning = f.Dialog<MessageWindow>();
        Assert.Equal(MessageKind.Warning, warning.Kind);
        ShellFixture.Click(warning, "OK");
        Assert.True(task.IsCompleted);
        Assert.Contains("E 出力デバイスを開き直せませんでした", f.Rig.Logger.Lines);
    });

    [Fact]
    public void 出力デバイスを一覧から選ぶ() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Window.OutputDeviceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
        ContextMenu menu = f.Window.OutputDeviceMenu!;
        Assert.Equal(new object?[] { "既定のデバイス", "スピーカー", "ヘッドホン" }, menu.Items.OfType<MenuItem>().Select(m => m.Header));
        Assert.True(((MenuItem)menu.Items[0]!).IsChecked);
        ((MenuItem)menu.Items[2]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Ui.Flush();
        Assert.Equal("hp", f.Rig.Output.Started[^1]);
        Assert.Equal("hp", f.Shell.AppSettings.OutputDeviceId);
        menu.Close();

        // 一覧を読めなくても既定のデバイスは選べる。開けなければ知らせる
        f.Rig.Output.ListError = new InvalidOperationException("一覧なし");
        f.Window.OpenOutputDeviceMenu();
        Assert.Single(f.Window.OutputDeviceMenu!.Items);
        Assert.Contains("W 出力デバイスの一覧を取得できませんでした", f.Rig.Logger.Lines);
        f.Window.OutputDeviceMenu.Close();
        f.Rig.Output.StartError = new InvalidOperationException("開けない");
        Task task = f.Window.ChangeOutputDeviceAsync(null);
        ShellFixture.Click(f.Dialog<MessageWindow>(), "OK");
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void MIDI機器を一覧から選ぶ_信号で丸が光り_しばらくで消える() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.Equal("MIDI: 未接続 ▾", f.Window.MidiDeviceText.Text);
        f.Window.MidiDeviceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
        ContextMenu menu = f.Window.MidiDeviceMenu!;
        Assert.Equal(new object?[] { "すべての機器（自動）", "キーボード" }, menu.Items.OfType<MenuItem>().Select(m => m.Header));
        Assert.True(((MenuItem)menu.Items[0]!).IsChecked);
        ((MenuItem)menu.Items[1]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Ui.Flush();
        Assert.Equal("キーボード", f.Rig.Midi.Opened[^1]);
        Assert.Equal("キーボード", f.Shell.AppSettings.MidiInputDevice);
        menu.Close();

        // 一覧を読めなくても「すべての機器」と案内は出す
        f.Rig.Midi.ListError = new InvalidOperationException("一覧なし");
        f.Window.OpenMidiDeviceMenu();
        MenuItem[] items = f.Window.MidiDeviceMenu!.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(3, items.Length);
        Assert.False(items[^1].IsEnabled);
        Assert.Contains("W MIDI 機器の一覧を取得できませんでした", f.Rig.Logger.Lines);
        f.Window.MidiDeviceMenu.Close();

        // つないだ機器の表示
        f.Shell.UpdateMidiDevices(new[] { "キーボード", "パッド" }, new[] { "パッド" }, Array.Empty<string>());
        Ui.Flush();
        Assert.Equal("MIDI: キーボード ほか1台 ▾", f.Window.MidiDeviceText.Text);

        // 信号の丸
        IBrush? off = f.Window.MidiLamp.Fill;
        f.Shell.PulseMidiActivity();
        Ui.Flush();
        Assert.NotEqual(off, f.Window.MidiLamp.Fill);
        f.Window.TurnOffMidiLamp();
        Assert.Equal(off, f.Window.MidiLamp.Fill);
    });

    [Fact]
    public void キー割り当てでOKなら反映しキーを登録できる() => Ui.Run(() =>
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        Task task = f.Window.OpenKeyAssignAsync();
        KeyAssignWindow dialog = f.Dialog<KeyAssignWindow>();
        Assert.EndsWith(KeyAssignWindow.MacNote, dialog.FindControl<TextBlock>("NoteText")!.Text);
        var vm = (ShortcutSettingsViewModel)dialog.DataContext!;
        vm.SelectedRow = vm.Rows.First(r => r.Command.Id == "App.KeyAssign");

        // 待っていないときのキーは何もしない。「キーを登録」の後のキーを登録する（⌘ は Ctrl）
        HeadlessWindowExtensions.KeyPress(dialog, Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        vm.CaptureKeyCommand.Execute(null);
        HeadlessWindowExtensions.KeyPress(dialog, Key.K, RawInputModifiers.Meta, PhysicalKey.K, "k");
        Ui.Flush();
        Assert.Equal("Ctrl+K", vm.SelectedRow!.KeyText);
        ShellFixture.Click(dialog, "OkButton");
        Assert.True(task.IsCompleted);
        Assert.Equal(new KeyGesture(Key.K, KeyModifiers.Meta), f.Window.KeyAssignMenuItem.InputGesture);

        // キャンセルなら変えない
        task = f.Window.OpenKeyAssignAsync();
        dialog = f.Dialog<KeyAssignWindow>();
        Assert.DoesNotContain(KeyAssignWindow.MacNote, new KeyAssignWindow((ShortcutSettingsViewModel)dialog.DataContext!, OsKind.Windows).FindControl<TextBlock>("NoteText")!.Text);
        ShellFixture.Click(dialog, "CancelButton");
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void ヘルプのダイアログを開いて閉じる() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Shell.OpenAboutCommand.Execute(null);
        AboutWindow about = f.Dialog<AboutWindow>();
        Assert.Equal(AboutWindow.RepositoryUrl, about.FindControl<Button>("LinkButton")!.Content);
        ShellFixture.Click(about, "LinkButton");

        // ライセンス一覧（埋め込んだ THIRD-PARTY-NOTICES.md、Issue #177）
        ShellFixture.Click(about, "LicenseButton");
        Ui.Flush();
        LicenseWindow licenses = about.OwnedWindows.OfType<LicenseWindow>().Single();
        Assert.Equal(ThirdPartyNotices.Title, licenses.FindControl<TextBlock>("PageTitle")!.Text);
        Assert.Contains("GeneralUser GS", licenses.FindControl<TextBlock>("PageBody")!.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--", licenses.FindControl<TextBlock>("PageBody")!.Text, StringComparison.Ordinal);
        ShellFixture.Click(licenses, "CloseButton");
        Assert.Empty(about.OwnedWindows);
        ShellFixture.Click(about, "CloseButton");

        f.Shell.ShowChangelogCommand.Execute(null);
        ChangelogWindow changelog = f.Dialog<ChangelogWindow>();
        Assert.Equal("更新履歴", changelog.Title);
        Assert.False(changelog.FindControl<TextBlock>("EmptyText")!.IsVisible);
        ShellFixture.Click(changelog, "CloseButton");

        new ReleaseNotesWindow(f.Shell).Show(f.Window);
        ReleaseNotesWindow notes = f.Dialog<ReleaseNotesWindow>();
        ShellFixture.Click(notes, "LaterButton");

        MenuItem help = f.Window.MainMenu.Items.OfType<MenuItem>().Last();
        ShellFixture.Press(ShellFixture.Item(help, "利用上の注意(_N)…"));
        UsageNoticesWindow usage = f.Dialog<UsageNoticesWindow>();
        Assert.NotEmpty(usage.FindControl<ItemsControl>("NoticeList")!.Items);
        ShellFixture.Click(usage, "CloseButton");
        Assert.Empty(f.Window.OwnedWindows);
    });

    [Fact]
    public void 更新があればステータスバーに出し更新内容を開ける() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        f.Rig.Update.Installed = true;
        f.Rig.Update.Available = new UpdateCheckResult("9.9.9", "## 9.9.9\n\n- 新しい機能");
        Task check = f.Shell.CheckForUpdateAsync(manual: true);
        for (int i = 0; i < 20 && !check.IsCompleted; i++)
        {
            Ui.Flush();
        }

        Ui.Flush();
        Assert.True(f.Window.ReleaseNotesButton.IsVisible);
        Assert.True(f.Window.ApplyUpdateButton.IsVisible);
        f.Window.ReleaseNotesButton.Command!.Execute(null);
        ReleaseNotesWindow notes = f.Dialog<ReleaseNotesWindow>();
        ShellFixture.Click(notes, "LaterButton");
        Assert.Empty(f.Window.OwnedWindows);
    });

    [Fact]
    public void デザイナー用の作り方でも作れる() => Ui.Run(() =>
    {
        Assert.Equal("設定", new SettingsWindow().Title);
        Assert.Equal(KeyAssignWindow.Note.Length > 0, new KeyAssignWindow().FindControl<TextBlock>("NoteText")!.Text!.StartsWith(KeyAssignWindow.Note, StringComparison.Ordinal));
        Assert.Equal(AboutWindow.RepositoryUrl, new AboutWindow().FindControl<Button>("LinkButton")!.Content);
        Assert.Equal(ThirdPartyNotices.MissingBody, new LicenseWindow().FindControl<TextBlock>("PageBody")!.Text);
        Assert.Throws<ArgumentNullException>(() => new LicenseWindow(null!));
        Assert.True(new ChangelogWindow().FindControl<TextBlock>("EmptyText")!.IsVisible);
        Assert.Equal("更新内容", new ReleaseNotesWindow().Title);
        Assert.Empty(new UsageNoticesWindow().FindControl<ItemsControl>("NoticeList")!.Items);
        Assert.Equal(FeedbackWindow.Privacy, new FeedbackWindow().FindControl<TextBlock>("PrivacyText")!.Text);
        Assert.NotEmpty(new PhoneImportWindow().FindControl<ItemsControl>("StepsList")!.Items);
        Assert.Throws<ArgumentNullException>(() => new SettingsWindow(null!));
        Assert.Equal("データと容量", new DataStorageWindow().Title);
        Assert.Throws<ArgumentNullException>(() => new DataStorageWindow(null!));
        Assert.Throws<ArgumentNullException>(() => new AboutWindow(null!));
        Assert.Throws<ArgumentNullException>(() => new ChangelogWindow("x", null!));
        Assert.Throws<ArgumentNullException>(() => new ReleaseNotesWindow(null!));
        Assert.Throws<ArgumentNullException>(() => new UsageNoticesWindow(null!));
        Assert.Throws<ArgumentNullException>(() => new FeedbackWindow(null!));
        Assert.Throws<ArgumentNullException>(() => new PhoneImportWindow(null!));
        new KeyAssignWindow().Close(); // 中身のないまま閉じても動く
    });

    [Fact]
    public void 意見を送ると知らせて閉じる() => Ui.Run(() =>
    {
        var feedback = new FakeFeedback();
        using var f = new ShellFixture(feedback: feedback);
        Assert.True(f.Window.FeedbackMenuItem.IsVisible);
        f.Window.FeedbackMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        FeedbackWindow dialog = f.Dialog<FeedbackWindow>();
        var vm = (FeedbackViewModel)dialog.DataContext!;
        Assert.True(vm.HasScreenshot);
        List<RadioButton> kinds = dialog.KindButtons.ToList();
        Assert.True(kinds[0].IsChecked);
        kinds[1].IsChecked = true;
        Assert.Same(vm.Kinds[1], vm.SelectedKind);
        kinds[1].IsChecked = false;
        Assert.Same(vm.Kinds[1], vm.SelectedKind);

        vm.Message = "テストの意見です";
        vm.SendCommand.Execute(null);
        Ui.Flush();
        MessageWindow done = dialog.OwnedWindows.OfType<MessageWindow>().Single();
        ShellFixture.Click(done, "OK");
        Assert.Single(feedback.Sent);
        Assert.False(dialog.IsVisible);

        // キャンセル
        Task task = f.Window.OpenFeedbackAsync();
        ShellFixture.Click(f.Dialog<FeedbackWindow>(), "CancelButton");
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void 送り先がなければ意見の画面を出さない() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.True(f.Window.OpenFeedbackAsync().IsCompleted);
        Assert.Empty(f.Window.OwnedWindows);
        Assert.Null(FeedbackWindow.ToImage(null));
    });

    [Fact]
    public void スマホから取り込みは1つだけ開く() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        MenuItem tools = f.Window.MainMenu.Items.OfType<MenuItem>().ElementAt(3);
        ShellFixture.Press(ShellFixture.Item(tools, "スマホから取り込み(_P)…"));
        PhoneImportWindow first = f.Window.PhoneImportWindow!;
        f.Window.OpenPhoneImport();
        Assert.Same(first, f.Window.PhoneImportWindow);
        var vm = (PhoneImportViewModel)first.DataContext!;

        // 開くと受け付けを始め、アドレスがあれば QR コードを出す（ネットワークのない環境では出さない）
        Assert.Equal(vm.PageUrl is not null && vm.IsRunning, first.HasQr);
        vm.StartCommand.Execute(null);
        Ui.Flush();
        Assert.Equal(vm.PageUrl is not null && vm.IsRunning, first.HasQr);
        vm.StopCommand.Execute(null);
        Ui.Flush();
        Assert.False(first.HasQr);
        vm.CopyShortcutUrlCommand.Execute(null);

        // 合言葉を作り直すときは確かめる（いいえ）
        bool asked = false;
        MessageWindowAnswer.Once(f.Window, w =>
        {
            asked = true;
            ShellFixture.Click(w, "いいえ");
        });
        vm.RegenerateKeyCommand.Execute(null);
        Ui.Flush();
        Assert.True(asked);

        ShellFixture.Click(first, "CloseButton");
        Assert.Null(f.Window.PhoneImportWindow);
    });

    [Fact]
    public void 更新して最初の起動なら変更点を見せる() => Ui.Run(() =>
    {
        using var f = new ShellFixture(prepare: r => r.Settings.Save(ModeIds.App, new AppSettings { LastSeenVersion = "1.0.0", LastModeId = "player" }));
        Task task = f.Window.ShowWhatsNewAsync();
        ChangelogWindow dialog = f.Dialog<ChangelogWindow>();
        Assert.Equal("新しいバージョンの変更点", dialog.Title);
        ShellFixture.Click(dialog, "CloseButton");
        Assert.True(task.IsCompleted);

        // 2 回目は出さない
        Assert.True(f.Window.ShowWhatsNewAsync().IsCompleted);
    });

    [Fact]
    public void 変更点を出せなくてもログに残して続ける() => Ui.Run(() =>
    {
        var f = new ShellFixture(prepare: r => r.Settings.Save(ModeIds.App, new AppSettings { LastSeenVersion = "1.0.0", LastModeId = "player" }), show: false);
        Task task = f.Window.ShowWhatsNewAsync(); // 表示していない親には出せない
        Ui.Flush();
        Assert.True(task.IsCompleted);
        Assert.Contains("W 変更点の表示に失敗しました", f.Rig.Logger.Lines);
        f.Host.Dispose();
    });

    [Fact]
    public void 不具合の情報を送るかを初回だけ聞く() => Ui.Run(() =>
    {
        using var f = new ShellFixture();
        Assert.True(f.Shell.NeedsCrashReportConsent);
        Task task = f.Window.AskCrashReportConsentAsync();
        MessageWindow question = f.Dialog<MessageWindow>();
        Assert.Equal(MessageKind.Question, question.Kind);
        ShellFixture.Click(question, "はい");
        Assert.True(task.IsCompleted);
        Assert.True(f.Shell.AppSettings.SendCrashReports);
        Assert.True(f.Window.AskCrashReportConsentAsync().IsCompleted);
    });
}

/// <summary>次に開くメッセージに答える（待っている間に画面のスレッドで探して答える）。</summary>
internal static class MessageWindowAnswer
{
    public static void Once(Window owner, Action<MessageWindow> answer, int tries = 100)
    {
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            MessageWindow? w = owner.OwnedWindows.OfType<MessageWindow>().LastOrDefault();
            if (w is not null)
            {
                answer(w);
            }
            else if (tries > 0)
            {
                Once(owner, answer, tries - 1);
            }
        });
    }
}
