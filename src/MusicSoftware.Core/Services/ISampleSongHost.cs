namespace MusicSoftware.Core.Services;

/// <summary>
/// サンプル曲を開けるモード（シーケンサー）。ようこそ画面の「サンプル曲を開く」から使う。
/// </summary>
public interface ISampleSongHost
{
    /// <summary>
    /// サンプル曲を「無題」として開く（保存していない変更があれば確認する）。
    /// 開いたら true、取り消した・開けなかったら false。UI スレッドから呼ぶ。
    /// </summary>
    bool OpenSampleSong();
}
