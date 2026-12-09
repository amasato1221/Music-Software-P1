using Avalonia.Controls;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Shared.Avalonia.Modes;

/// <summary>
/// モードのロジックと画面をまとめて作る（Avalonia 版。WPF 版の IModeViewFactory と同じ役割）。
/// 各モードの *.Avalonia プロジェクトに1つ置き、App.Avalonia の ModeCatalog に登録する。
/// </summary>
public interface IModeViewFactory
{
    /// <summary>モードのロジック側</summary>
    IModeModule Module { get; }

    /// <summary>モードの画面を作る（DataContext は Module.ViewModel を設定して返す）。</summary>
    Control CreateView();
}
