namespace MusicSoftware.Sequencer.AudioTracks;

/// <summary>音声トラックとして追加する音声ファイル1つ。</summary>
/// <param name="Name">トラック名（空ならファイル名）</param>
/// <param name="FilePath">音声ファイルの場所（絶対パス。コピーせずに参照する）</param>
/// <param name="StartTick">クリップを置く位置（ティック、負なら 0）</param>
/// <param name="SourceTempo">音声の元のテンポ（BPM）。分かっていればクリップを曲のテンポに合わせる（Issue #166）。分からなければ null</param>
public sealed record AudioTrackSource(string Name, string FilePath, long StartTick = 0, double? SourceTempo = null);

/// <summary>音声トラックの追加の結果。</summary>
/// <param name="Added">追加したトラックの数</param>
/// <param name="Skipped">追加できなかったファイルの数（読めない・トラックの上限）</param>
/// <param name="Message">利用者に見せる説明</param>
public sealed record AudioTrackAddResult(int Added, int Skipped, string Message);
