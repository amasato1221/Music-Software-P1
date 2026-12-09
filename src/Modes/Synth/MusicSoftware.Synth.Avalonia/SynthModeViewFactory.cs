using Avalonia.Controls;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Modes;
using MusicSoftware.Shared.Avalonia.Modes;
using MusicSoftware.Synth.Avalonia.Views;
using MusicSoftware.Synth.ViewModels;

namespace MusicSoftware.Synth.Avalonia;

/// <summary>
/// シンセサイザーモードのロジックと画面を作る（Avalonia 版）。App.Avalonia の ModeCatalog に登録する。
/// CreateView はシンセサイザーの画面（<see cref="SynthView"/>）を返す。
/// </summary>
public sealed class SynthModeViewFactory : IModeViewFactory
{
    /// <summary>作成する。</summary>
    public SynthModeViewFactory(ModeContext context)
        : this(SynthMode.Create(context))
    {
    }

    /// <summary>作ったモードを使って作成する（テスト用）。</summary>
    internal SynthModeViewFactory(IModeModule module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    /// <inheritdoc />
    public IModeModule Module { get; }

    /// <inheritdoc />
    public Control CreateView() => Module.ViewModel switch
    {
        SynthViewModel synth => new SynthView(synth),
        PlaceholderViewModel placeholder => new PlaceholderView(placeholder),
        _ => throw new InvalidOperationException("シンセサイザーの画面を作れません。"),
    };
}
