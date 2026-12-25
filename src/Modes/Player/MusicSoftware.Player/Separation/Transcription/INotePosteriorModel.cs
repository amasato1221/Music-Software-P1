
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>採譜モデル1回分の計算（窓1つ）。</summary>
public interface INotePosteriorModel : IDisposable
{
    /// <summary>
    /// 窓1つ（<see cref="BasicPitch.WindowSamples"/> サンプル、22050Hz モノラル）を計算する。
    /// </summary>
    /// <param name="window">入力</param>
    /// <param name="frames">音が鳴っている確からしさの出力先（<see cref="BasicPitch.WindowFrames"/> × <see cref="BasicPitch.PitchCount"/>）</param>
    /// <param name="onsets">音の出だしの確からしさの出力先（同じ大きさ）</param>
    void Run(ReadOnlySpan<float> window, Span<float> frames, Span<float> onsets);
}
