using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Services;

/// <summary>曲のテンポと拍子（曲の最初の値）。</summary>
/// <param name="Bpm">テンポ（BPM、4分音符＝1拍）</param>
/// <param name="Numerator">拍子の分子（1小節の拍数）</param>
/// <param name="Denominator">拍子の分母（4 なら4分音符）</param>
public sealed record SongTempo(double Bpm, int Numerator, int Denominator);

/// <summary>
/// 開いている曲のテンポを教える窓口（シーケンサー）。
/// モード（IModeModule）がこのインターフェースも実装すると、App が <see cref="SongTempoProxy"/> でつなぐ。UI スレッドから呼ぶ。
/// </summary>
public interface ISongTempoSource
{
    /// <summary>今開いている曲のテンポと拍子（教えられないときは null）</summary>
    SongTempo? CurrentTempo { get; }
}

/// <summary>
/// ほかのモード（録音の「曲のテンポに合わせる」など）がシーケンサーの曲のテンポを読む中継（Issue #178）。
/// App が全モードを作った後に <see cref="Connect"/> でつなぐ。つながっていなければテンポは読めない。
/// </summary>
public sealed class SongTempoProxy
{
    /// <summary>本物の読み先（未設定なら null）</summary>
    public ISongTempoSource? Target { get; set; }

    /// <summary>読めるか（つながっているか）</summary>
    public bool IsConnected => Target is not null;

    /// <summary>今の曲のテンポと拍子（つながっていない・読めないときは null）</summary>
    public SongTempo? CurrentTempo => Target?.CurrentTempo;

    /// <summary>
    /// モードの中から、使えてテンポを教えられるものを探してつなぐ。見つからなければつながっていない状態にする。
    /// </summary>
    public void Connect(IEnumerable<IModeModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        Target = modules.FirstOrDefault(m => m.IsAvailable && m is ISongTempoSource) as ISongTempoSource;
    }
}
