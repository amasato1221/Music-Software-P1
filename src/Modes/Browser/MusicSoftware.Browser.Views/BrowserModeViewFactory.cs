using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Wpf.Modes;

namespace MusicSoftware.Browser.Views;

/// <summary>
/// 素材ブラウザのロジックと画面を作る。App の ModeCatalog に登録する。
/// Windows 用の音声ファイルの読み込み（MP3 など）をロジックへ渡す。
/// </summary>
public sealed class BrowserModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="router">読み込み先・素材の知らせ元（ModeCatalog が全モードを作ったあとに登録する）</param>
    public BrowserModeViewFactory(ModeContext context, AssetLoadRouter router)
    {
        var audio = new PlatformAudioFiles(context.AudioFiles);
        Module = BrowserMode.Create(context, router, new BrowserPlatform { InfoReader = audio, FileOpener = audio });
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        BrowserViewModel viewModel => new BrowserView { DataContext = viewModel },
        _ => throw new InvalidOperationException("素材ブラウザの画面を作れません。"),
    };
}
