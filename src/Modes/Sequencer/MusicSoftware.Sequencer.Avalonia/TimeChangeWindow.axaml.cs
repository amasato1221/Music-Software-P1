using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Avalonia;

/// <summary>テンポ・拍子の変化（D-14、Issue #164）。OK で入力をダイアログの内容へ書き戻して true で閉じる。</summary>
public partial class TimeChangeWindow : Window
{
    private readonly TimeChangeDialogViewModel _dialog = new();

    /// <summary>プレビュー用（使わない）。</summary>
    public TimeChangeWindow()
    {
        InitializeComponent();
    }

    /// <summary>作成する。</summary>
    public TimeChangeWindow(TimeChangeDialogViewModel dialog)
    {
        _dialog = dialog ?? throw new ArgumentNullException(nameof(dialog));
        InitializeComponent();
        TitleText.Text = dialog.Title;
        TempoCheck.IsChecked = dialog.ChangeTempo;
        MeterCheck.IsChecked = dialog.ChangeMeter;

        // 1 小節目は曲の最初の値なので、変える・変えないは選べない
        TempoCheck.IsEnabled = !dialog.IsFirstBar;
        MeterCheck.IsEnabled = !dialog.IsFirstBar;
        BpmBox.Text = dialog.Bpm.ToString("0.##", CultureInfo.InvariantCulture);
        NumeratorBox.Text = dialog.Numerator.ToString(CultureInfo.InvariantCulture);
        DenominatorBox.ItemsSource = TimeChangeDialogViewModel.Denominators;
        DenominatorBox.SelectedItem = dialog.Denominator;
        NoteText.Text = dialog.IsFirstBar
            ? "テンポ欄・拍子欄と同じ、曲の最初の値です。"
            : "印を外すと、この小節の変化をなくします（前の小節の値が続きます）。";
        Opened += (_, _) => BpmBox.Focus();
    }

    /// <summary>入力をダイアログの内容へ書き戻す。正しくなければ説明を出して false。</summary>
    internal bool Commit()
    {
        _dialog.ChangeTempo = TempoCheck.IsChecked == true;
        _dialog.ChangeMeter = MeterCheck.IsChecked == true;
        _dialog.Bpm = double.TryParse(BpmBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) ? bpm : double.NaN;
        _dialog.Numerator = int.TryParse(NumeratorBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        _dialog.Denominator = DenominatorBox.SelectedItem is int d ? d : 4;
        if (_dialog.Error is { } error)
        {
            NoteText.Text = error;
            return false;
        }

        return true;
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (Commit())
        {
            Close(true);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
