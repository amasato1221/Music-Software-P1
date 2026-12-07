using MusicSoftware.Player.Chords;

namespace MusicSoftware.Player.Services;

/// <summary>曲全体のコードの並びを作る。</summary>
public interface IChordAnalyzer
{
    /// <summary>解析する（裏のスレッドで呼ばれる）。読めない場合は例外。</summary>
    ChordTimeline Analyze(string path, CancellationToken cancellationToken);
}
