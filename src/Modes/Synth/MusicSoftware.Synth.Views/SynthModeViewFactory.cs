using System.Windows;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Synth.ViewModels;
using MusicSoftware.Synth.Views.Views;

namespace MusicSoftware.Synth.Views;

/// <summary>
/// シンセサイザーモードのロジックと画面を作る。App の ModeCatalog に登録済み。
/// CreateView はシンセサイザーの画面（<see cref="SynthView"/>）を返す。
/// </summary>
public sealed class SynthModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SynthModeViewFactory(ModeContext context)
    {
        Module = SynthMode.Create(context);
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public FrameworkElement CreateView() => Module.ViewModel switch
    {
        SynthViewModel synth => new SynthView(synth),
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("シンセサイザーの画面を作れません。"),
    };
}
