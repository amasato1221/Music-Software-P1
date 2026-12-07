using System.Windows;
using MusicSoftware.Core.Modes;

namespace MusicSoftware.Shared.Wpf.Modes;

/// <summary>
/// モードのロジックと画面をまとめて作る。各 *.Views プロジェクトに1つ置き、App の ModeCatalog に登録する。
/// </summary>
public interface IModeViewFactory
{
    /// <summary>モードのロジック側</summary>
    IModeModule Module { get; }

    /// <summary>モードの画面を作る（DataContext は Module.ViewModel を設定して返す）。</summary>
    FrameworkElement CreateView();
}
