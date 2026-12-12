using NAudio.Wave;

namespace MusicSoftware.Audio.Abstractions;

/// <summary>録音デバイス（マイク・ライン入力）からの入力。</summary>
public interface IAudioInput
{
    /// <summary>入力サンプルが届いたときに発生する（音声スレッドから呼ばれる）。</summary>
    event EventHandler<AudioInputEventArgs>? DataAvailable;

    /// <summary>入力が止まったときに発生する。異常終了の場合は例外が渡される。</summary>
    event EventHandler<Exception?>? Stopped;

    /// <summary>入力中かどうか</summary>
    bool IsRunning { get; }

    /// <summary>入力中の形式（停止中は null）</summary>
    WaveFormat? CurrentFormat { get; }

    /// <summary>
    /// 入力の遅延（音が鳴ってからアプリに届くまで）。停止中や分からない実装では 0。
    /// 録音した音の位置を補正するのに使う。
    /// </summary>
    TimeSpan Latency => TimeSpan.Zero;

    /// <summary>入力デバイスの一覧</summary>
    IReadOnlyList<AudioDeviceInfo> GetDevices();

    /// <summary>入力を開始する。</summary>
    /// <param name="deviceId">デバイスID（null は既定のデバイス）</param>
    /// <param name="requestedFormat">希望する形式（デバイスが対応しない場合は変換する）</param>
    void Start(string? deviceId, WaveFormat requestedFormat);

    /// <summary>入力を止める。</summary>
    void Stop();
}

/// <summary>オーディオデバイスの情報。</summary>
/// <param name="Id">デバイスID</param>
/// <param name="Name">表示名</param>
/// <param name="IsDefault">既定のデバイスか</param>
public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault);

/// <summary>入力サンプル（float、チャンネルはインターリーブ）。Samples は使い回されるため、保持する場合はコピーする。</summary>
public sealed class AudioInputEventArgs : EventArgs
{
    /// <summary>作成する。</summary>
    public AudioInputEventArgs(float[] samples, int count)
    {
        Samples = samples;
        Count = count;
    }

    /// <summary>サンプル</summary>
    public float[] Samples { get; }

    /// <summary>有効なサンプル数</summary>
    public int Count { get; }
}
