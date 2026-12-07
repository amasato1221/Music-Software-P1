using NAudio.Wave;

namespace MusicSoftware.Player.Playback;

/// <summary>
/// 音楽ファイルを読み込んで float のサンプルにする部品（MediaFoundation などの実装は画面側のプロジェクトにある）。
/// </summary>
public interface IAudioDecoder : ISampleProvider, IDisposable
{
    /// <summary>現在の読み込み位置</summary>
    TimeSpan CurrentTime { get; set; }

    /// <summary>曲の長さ</summary>
    TimeSpan TotalTime { get; }
}
