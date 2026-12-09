using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.Browser.Avalonia;

/// <summary>
/// 素材ブラウザのロジックと画面を作る（Avalonia 版。WPF 版の BrowserModeViewFactory と同じ役割）。
/// OS ごとの音声ファイルの読み込み（MP3 など）をロジックへ渡す。App.Avalonia の ModeCatalog に登録する。
/// </summary>
public sealed class BrowserModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="router">読み込み先・素材の知らせ元（ModeCatalog が全モードを作ったあとに登録する）</param>
    public BrowserModeViewFactory(ModeContext context, AssetLoadRouter router)
    {
        ArgumentNullException.ThrowIfNull(context);
        var audio = new PlatformAudioFiles(context.AudioFiles);
        Module = BrowserMode.Create(context, router, new BrowserPlatform { InfoReader = audio, FileOpener = audio });
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => new BrowserView { DataContext = (BrowserViewModel)Module.ViewModel };
}
