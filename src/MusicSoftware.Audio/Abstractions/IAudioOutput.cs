using MusicSoftware.Core.Settings;
using NAudio.Wave;

namespace MusicSoftware.Audio.Abstractions;

/// <summary>
/// 共通ミキサー。全モードの音をここに集めて1つの出力デバイスから鳴らす。
/// 内部形式は 48kHz・ステレオ・32bit 浮動小数点。
/// </summary>
public interface IAudioOutput
{
    /// <summary>デバイスの変更・復帰が起きたときに発生する。</summary>
    event EventHandler? DeviceChanged;

    /// <summary>ミキサーの内部形式（48000Hz、2ch、IEEE float）</summary>
    WaveFormat MixFormat { get; }

    /// <summary>全体の音量（0～1）</summary>
    float MasterVolume { get; set; }

    /// <summary>
    /// 音割れ防止（出口のリミッター、Issue #246）を働かせるか。
    /// 既定の実装は常に true で、設定しても何もしない（テスト用の偽物など）。
    /// </summary>
    bool LimiterEnabled
    {
        get => true;
        set { }
    }

    /// <summary>出力デバイス名</summary>
    string DeviceName { get; }

    /// <summary>出力の遅延</summary>
    TimeSpan Latency { get; }

    /// <summary>低遅延（排他モード）で鳴らしているか。排他モードがない OS・実装では常に false。</summary>
    bool IsExclusive => false;

    /// <summary>実際に鳴らしている方式（選んだ方式で開けなかった場合は標準になる）</summary>
    AudioOutputMode ActiveMode => IsExclusive ? AudioOutputMode.Exclusive : AudioOutputMode.Shared;

    /// <summary>
    /// 出力デバイスを開いていて、音を鳴らせる状態か。
    /// デバイスを開けなかった・開き直せなかった場合は false（再生しても音が出ない）。
    /// </summary>
    bool IsDeviceOpen => true;

    /// <summary>
    /// 音声処理の負荷と音切れの目安（ステータスバーの「負荷」用、Issue #189）。測らない実装では null。
    /// </summary>
    Mixing.AudioLoadMeter? Load => null;

    /// <summary>
    /// 音を追加する。形式が違う場合は自動で変換する（リサンプリング・モノラル→ステレオ）。
    /// 戻り値を Dispose するとミキサーから外れる。
    /// </summary>
    /// <param name="source">追加する音</param>
    /// <param name="name">名前（ログ・確認用）</param>
    IDisposable AddSource(ISampleProvider source, string name);
}
