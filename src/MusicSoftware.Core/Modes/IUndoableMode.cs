using MusicSoftware.Core.Editing;

namespace MusicSoftware.Core.Modes;

/// <summary>
/// 元に戻す・やり直しに対応したモード。<see cref="IModeModule"/> と一緒に実装すると、
/// シェルが Ctrl+Z（元に戻す）、Ctrl+Y / Ctrl+Shift+Z（やり直し）と「編集」メニューを表示中のモードの履歴へつなぐ。
/// </summary>
public interface IUndoableMode
{
    /// <summary>このモードの履歴（モードの画面で行った操作を積む）</summary>
    UndoHistory History { get; }
}
