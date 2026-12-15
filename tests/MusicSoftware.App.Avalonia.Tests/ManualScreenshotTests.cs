using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using MusicSoftware.App.Avalonia.Views;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.ViewModels;
using MusicSoftware.Shared.Avalonia.Controls;

namespace MusicSoftware.App.Avalonia.Tests;

/// <summary>
/// 説明書（Mac 版の PDF）に載せる画面の写真を撮る（docs/02_詳細設計書.md 2.23）。
/// 本物の 7 モードでメイン画面を作り、モードごと・ミキサー・ステップ入力・ようこそ・使い方・設定・機能ツアーを PNG にする。
/// 写真と同じ名前の .json に、機能ツアーの目印（CoachMark.Id）の付いた部品の位置を書く（説明書で番号の枠を描くため）。
/// 保存先は TestResults/manual-shots/mac。ファイル名は Windows 版（画面プレビューのテスト）と同じにする。
/// </summary>
public class ManualScreenshotTests
{
    /// <summary>写真の大きさ（Windows 版の画面プレビューと同じ）</summary>
    private const double ShotWidth = 1400;

    /// <summary>写真の高さ</summary>
    private const double ShotHeight = 880;

    private static readonly string OutputDir = FindOutputDir();

    [Fact]
    public void 説明書の画面写真を撮る() => Ui.Run(() =>
    {
        // アプリ（App.axaml）と同じ暗い配色にする（テスト用のアプリは配色の指定がないため）。終わったら戻す
        Application app = Application.Current!;
        ThemeVariant? before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = ThemeVariant.Dark;
        try
        {
            TakeShots();
        }
        finally
        {
            app.RequestedThemeVariant = before;
        }
    });

    private static void TakeShots()
    {
        using var f = new ShellFixture(os: OsKind.MacOS);
        // 使い方はアプリに埋め込んだ本物の docs/使い方/ を読む
        f.Shell.LoadUserGuide(UserGuideResources.Read(typeof(MusicSoftware.App.Avalonia.App).Assembly, f.Rig.Logger));
        f.Window.Width = ShotWidth;
        f.Window.Height = ShotHeight;
        Ui.Flush();
        var written = new List<string>();

        PrepareSequencer(f);
        var modes = f.Shell.Modes;
        for (int i = 0; i < modes.Count; i++)
        {
            // パネル（素材ブラウザ）は左に常に出ているので、モード画面の写真に一緒に写る
            if (f.Shell.IsPanel(modes[i].Id))
            {
                continue;
            }

            f.Shell.SelectedIndex = i;
            Ui.Flush();
            written.Add(Save(f.Window, $"{i + 1:00}_{Safe(modes[i].DisplayName)}"));
        }

        int seq = modes.ToList().FindIndex(m => m.Id == ModeIds.Sequencer);
        if (seq >= 0 && modes[seq].ViewModel is SequencerViewModel vm)
        {
            f.Shell.SelectedIndex = seq;
            vm.IsMixerView = true;
            Ui.Flush();
            written.Add(Save(f.Window, "08_シーケンサー_ミキサー"));
            vm.IsStepView = true;
            Ui.Flush();
            written.Add(Save(f.Window, "09_シーケンサー_ステップ入力"));
            vm.IsArrangeView = true;
            Ui.Flush();
            written.Add(Save(f.Window, "09b_シーケンサー_アレンジ"));
            vm.IsPianoRollView = true;
            Ui.Flush();
        }

        f.Shell.ShowWelcomeCommand.Execute(null);
        written.Add(Save(f.Dialog<WelcomeWindow>(), "11_ようこそ"));
        f.Dialog<WelcomeWindow>().Close();
        Ui.Flush();

        f.Shell.SelectedIndex = seq;
        f.Shell.ShowUserGuideCommand.Execute(null);
        written.Add(Save(f.Dialog<UserGuideWindow>(), "12_使い方"));
        f.Dialog<UserGuideWindow>().Close();
        Ui.Flush();

        f.Shell.OpenSettingsCommand.Execute(null);
        written.Add(Save(f.Dialog<SettingsWindow>(), "15_設定"));
        f.Dialog<SettingsWindow>().Close();
        Ui.Flush();

        // 機能ツアー（最初の場所）
        Task tour = f.Window.RunTourAsync();
        Ui.Flush();
        written.Add(Save(f.Window, "13_機能ツアー_はじめ"));
        f.Window.TourOverlay.SkipButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
        Assert.True(tour.IsCompleted);

        // 6 モード＋ミキサー＋ステップ入力＋ようこそ＋使い方＋設定＋機能ツアー
        Assert.Equal(13, written.Count);
        Assert.All(written, p => Assert.True(new FileInfo(p).Length > 1000, p));
    }

    // シーケンサーにトラックとノートを入れる（Windows 版の画面プレビューと同じ内容）
    private static void PrepareSequencer(ShellFixture f)
    {
        if (f.Shell.Modes.Select(m => m.ViewModel).OfType<SequencerViewModel>().FirstOrDefault() is not { } vm)
        {
            return;
        }

        string[] names = { "ドラム", "ベース", "ピアノ", "ストリングス", "リード", "パッド" };
        while (vm.Tracks.Count < names.Length && vm.AddTrackCommand.CanExecute(null))
        {
            vm.AddTrackCommand.Execute(null);
        }

        var random = new Random(1);
        for (int t = 0; t < vm.Tracks.Count; t++)
        {
            SequencerTrack track = vm.Tracks[t].Model;
            if (t < names.Length)
            {
                track.Name = names[t];
            }

            int baseNote = 48 + (t * 5);
            for (int k = 0; k < 24; k++)
            {
                track.Notes.Add(new NoteEvent(k * 240L, 220, baseNote + random.Next(0, 12), 50 + random.Next(0, 78)));
            }
        }

        vm.SelectedTrack = vm.Tracks[Math.Min(2, vm.Tracks.Count - 1)];
        Ui.Flush();
    }

    /// <summary>窓の中身を PNG にし、目印の付いた部品の位置を .json に書く。PNG のパスを返す。</summary>
    private static string Save(Window window, string name)
    {
        Ui.Flush();
        var size = window.Bounds.Size;
        var pixels = new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));
        Directory.CreateDirectory(OutputDir);
        string png = Path.Combine(OutputDir, name + ".png");
        using (var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96)))
        {
            bitmap.Render(window);
            using FileStream stream = File.Create(png);
            bitmap.Save(stream, new PngBitmapEncoderOptions());
        }

        var targets = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (string id in TargetIds())
        {
            if (CoachMark.Find(window, id) is { } control && control.TranslatePoint(default, window) is { } p)
            {
                targets[id] = new { x = Math.Round(p.X, 1), y = Math.Round(p.Y, 1), width = Math.Round(control.Bounds.Width, 1), height = Math.Round(control.Bounds.Height, 1) };
            }
        }

        string json = JsonSerializer.Serialize(new { width = pixels.Width, height = pixels.Height, targets });
        File.WriteAllText(Path.Combine(OutputDir, name + ".json"), json);
        return png;
    }

    /// <summary>機能ツアーの目印の一覧（TourTargets の定数すべて）。</summary>
    internal static IEnumerable<string> TargetIds() =>
        typeof(TourTargets).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(fi => fi.IsLiteral && fi.FieldType == typeof(string))
            .Select(fi => (string)fi.GetRawConstantValue()!);

    private static string Safe(string name)
        => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static string FindOutputDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MusicSoftware.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? Path.GetTempPath(), "TestResults", "manual-shots", "mac");
    }
}
