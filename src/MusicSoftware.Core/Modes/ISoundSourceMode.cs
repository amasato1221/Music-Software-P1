namespace MusicSoftware.Core.Modes;

/// <summary>
/// 音を出すモード。<see cref="IModeModule"/> と一緒に実装すると、シェルがステータスバーに
/// 「再生中: ○○」と出し、「すべての音を止める」（Ctrl+.）で止められるようにする（詳細設計書 2.21、Issue #121）。
/// </summary>
public interface ISoundSourceMode
{
    /// <summary>
    /// ステータスバーに「再生中」と出す音（曲の再生・試聴）が鳴っているか。
    /// 鍵盤を押している間だけ鳴る音（シンセ・サンプラーの演奏）は含めない。
    /// </summary>
    bool IsSounding { get; }

    /// <summary><see cref="IsSounding"/> が変わった（どのスレッドから呼んでもよい。シェルが画面スレッドへ回す）</summary>
    event EventHandler? SoundingChanged;

    /// <summary>
    /// 鳴っている音をすべて止める。録音は止めない（録音のデータを失わないため）。鳴っていなければ何もしない。
    /// </summary>
    void StopSound();
}
