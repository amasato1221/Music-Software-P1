namespace MusicSoftware.Core.Modes;

/// <summary>パネルとして置くモードの、最初に置く場所。</summary>
public enum DockPanelSide
{
    /// <summary>左</summary>
    Left,

    /// <summary>右</summary>
    Right,

    /// <summary>下</summary>
    Bottom,
}

/// <summary>
/// 中央のモード画面（タブ）ではなく、横や下に置く小さなパネルとして表示するモード（素材ブラウザなど）。
/// <see cref="IModeModule"/> と一緒に実装する。パネルはほかのモード画面と同時に表示でき、
/// パネルを操作しても「今のモード」は切り替わらない（詳細設計書 2.13）。
/// </summary>
public interface IDockPanelMode
{
    /// <summary>最初に置く場所</summary>
    DockPanelSide DefaultSide { get; }

    /// <summary>最初の幅（左右に置くとき）または高さ（下に置くとき）。ピクセル。</summary>
    double DefaultSize { get; }
}
