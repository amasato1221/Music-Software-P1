using System.Windows;
using System.Windows.Threading;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Views.Devices;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Player.Views;

/// <summary>
/// プレイヤーモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// 再生位置・スペクトラム・A-B リピート・スリープタイマーの定期処理は、別のタブを表示中も続けるためここで動かす。
/// </summary>
public sealed class PlayerModeViewFactory : IModeViewFactory
{
    private readonly PlayerViewModel _viewModel;

    /// <summary>作成する（UI スレッドで呼ぶ）。</summary>
    public PlayerModeViewFactory(ModeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var deps = new PlayerDependencies
        {
            Engine = new PlaybackEngine(context.AudioOutput, AudioDecoders.Open),
            TagReader = new TagLibTagReader(),
            WaveformLoader = new WaveformLoader(),
            ChordAnalyzer = new ChordAnalyzer(),
        };
        Module = PlayerMode.Create(context, deps);
        _viewModel = (PlayerViewModel)Module.ViewModel;

        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => _viewModel.Tick();
        timer.Start();
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => new PlayerView(_viewModel);
}
