using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>書き出しダイアログ（D-08）。OK なら true、キャンセル・閉じたら false で閉じる。</summary>
public partial class ExportWindow : Window
{
    /// <summary>プレビュー用（使わない）。</summary>
    public ExportWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    /// <param name="viewModel">書き出しの設定</param>
    /// <param name="mp3Available">MP3 に変換できるか（できなければ形式の選択肢に出さず、理由の注記を出す）</param>
    public ExportWindow(ExportDialogViewModel viewModel, bool mp3Available)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        IReadOnlyList<Choice<AudioFormat>> formats = FormatsFor(viewModel.Formats, mp3Available);
        if (!formats.Contains(viewModel.Format))
        {
            // 前回 MP3 を選んでいた設定を、MP3 のない環境で開いたとき
            viewModel.Format = formats[0];
        }

        FormatBox.ItemsSource = formats;
        Mp3Note.IsVisible = !mp3Available;
        DataContext = viewModel;
    }

    /// <summary>形式の選択肢（MP3 に変換できなければ MP3 を除く）。</summary>
    public static IReadOnlyList<Choice<AudioFormat>> FormatsFor(IReadOnlyList<Choice<AudioFormat>> formats, bool mp3Available)
    {
        ArgumentNullException.ThrowIfNull(formats);
        return formats.Where(f => mp3Available || f.Value != AudioFormat.Mp3).ToList();
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
