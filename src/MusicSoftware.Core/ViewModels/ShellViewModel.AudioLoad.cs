using System.Globalization;

namespace MusicSoftware.Core.ViewModels;

/// <summary>ステータスバーの音声処理の負荷と音切れの案内（Issue #189、docs/02_詳細設計書.md 2.25）。</summary>
public sealed partial class ShellViewModel
{
    /// <summary>負荷が高いとみなす割合（これ以上は「負荷」の文字を警告の色にする）</summary>
    public const double HighAudioLoad = 0.8;

    /// <summary>音切れが起きたときにステータスバーへ出す文</summary>
    public const string DropoutMessage = "音が途切れました（処理が追いついていません）。「バッファを大きく…」から設定でバッファを大きくしてください。";

    private string _audioLoadText = "";
    private bool _isAudioLoadHigh;
    private bool _showBufferAdvice;
    private long _lastDropouts = -1;

    /// <summary>音声処理の負荷の表示（例「負荷 23%」。まだ測っていなければ空）</summary>
    public string AudioLoadText
    {
        get => _audioLoadText;
        private set => SetProperty(ref _audioLoadText, value);
    }

    /// <summary>負荷が <see cref="HighAudioLoad"/> 以上か</summary>
    public bool IsAudioLoadHigh
    {
        get => _isAudioLoadHigh;
        private set => SetProperty(ref _isAudioLoadHigh, value);
    }

    /// <summary>音切れが起きたので「バッファを大きく…」の案内を出しているか（押して設定を開くと消える）</summary>
    public bool ShowBufferAdvice
    {
        get => _showBufferAdvice;
        private set => SetProperty(ref _showBufferAdvice, value);
    }

    /// <summary>「バッファを大きく…」を押した：案内を消して設定を開く</summary>
    public void OpenBufferSettings()
    {
        ShowBufferAdvice = false;
        OpenSettingsCommand.Execute(null);
    }

    /// <summary>
    /// 一定間隔（画面のタイマー）で、出力の負荷と音切れの回数を入れる。
    /// 負荷を「負荷 n%」で出し、前回より音切れが増えていたら知らせて案内を出す（最初の 1 回は今の回数を覚えるだけ）。
    /// </summary>
    /// <param name="load">前回からの負荷（0～。1 以上は追いついていない。NaN・負は 0）</param>
    /// <param name="dropouts">起動してからの音切れの回数</param>
    public void UpdateAudioLoad(double load, long dropouts)
    {
        double value = double.IsNaN(load) ? 0 : Math.Max(0, load);
        AudioLoadText = string.Create(CultureInfo.InvariantCulture, $"負荷 {Math.Round(value * 100):0}%");
        IsAudioLoadHigh = value >= HighAudioLoad;
        if (_lastDropouts >= 0 && dropouts > _lastDropouts)
        {
            Report(DropoutMessage);
            ShowBufferAdvice = true;
        }

        _lastDropouts = dropouts;
    }
}
