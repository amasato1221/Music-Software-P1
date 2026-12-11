namespace MusicSoftware.Player.Separation;

/// <summary>
/// パート分離の AI モデル（決まった長さの区間を1回ずつ処理する）。
/// 入力はステレオ（左の全サンプルのあとに右の全サンプル）、出力はパートごとに同じ並び。
/// </summary>
public interface IStemModel : IDisposable
{
    /// <summary>1回に処理するフレーム数（HTDemucs は 343980 = 7.8 秒）</summary>
    int SegmentLength { get; }

    /// <summary>出力するパートの数</summary>
    int StemCount { get; }

    /// <summary>今計算に使っている装置（GPU で失敗して CPU に戻ると変わる）。既定は CPU。</summary>
    OnnxAccelerator Accelerator => OnnxAccelerator.Cpu;

    /// <summary>GPU から CPU に戻した理由（戻していなければ null）。既定は null。</summary>
    Exception? FallbackReason => null;

    /// <summary>
    /// 1区間を分離する。
    /// </summary>
    /// <param name="mix">入力（長さ 2×SegmentLength。前半が左、後半が右）</param>
    /// <param name="stems">出力先（長さ StemCount×2×SegmentLength。パートごとに左→右）</param>
    void Run(ReadOnlySpan<float> mix, Span<float> stems);
}
