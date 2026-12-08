namespace MusicSoftware.Core.Modes;

/// <summary>
/// 全画面表示に対応したモード。<see cref="IModeModule"/> と一緒に実装すると、
/// モードが全画面を求めたときにシェルがメニュー・タブ・ステータスバーを隠し、ウィンドウを画面いっぱいにする。
/// 別のモードへ切り替えるときと終了するときは、シェルが <see cref="ExitFullScreen"/> を呼んで元に戻す。
/// </summary>
public interface IFullScreenMode
{
    /// <summary>全画面表示を求めているか</summary>
    bool IsFullScreen { get; }

    /// <summary><see cref="IsFullScreen"/> が変わった</summary>
    event EventHandler? FullScreenChanged;

    /// <summary>全画面表示をやめる（全画面でなければ何もしない）。</summary>
    void ExitFullScreen();
}
