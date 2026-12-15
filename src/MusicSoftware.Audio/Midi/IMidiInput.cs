namespace MusicSoftware.Audio.Midi;

/// <summary>
/// MIDI キーボードの入力。表示中のモードだけが受け取れるよう、購読はモードの切替（OnActivated / OnDeactivated）に合わせて行う。
/// </summary>
public interface IMidiInput
{
    /// <summary>メッセージを受け取ったときに発生する（音声とは別のスレッドから呼ばれる）。</summary>
    event EventHandler<MidiMessage>? MessageReceived;

    /// <summary>開いているデバイス名（閉じているときは null。複数開いているときは「、」でつないだ名前）</summary>
    string? CurrentDevice { get; }

    /// <summary>開いているデバイス名の一覧（複数の機器を同時に使う実装では全部。既定は <see cref="CurrentDevice"/> の1台）</summary>
    IReadOnlyList<string> OpenDevices => CurrentDevice is { } device ? new[] { device } : Array.Empty<string>();

    /// <summary>
    /// 開いているデバイスが変わったときに発生する（抜き差しを見張る実装だけが起こす。UI 以外のスレッドから呼ばれることがある）。
    /// 既定の実装では起こらない。
    /// </summary>
    event EventHandler<MidiDevicesChangedEventArgs>? DevicesChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    /// <summary>MIDI 入力デバイス名の一覧</summary>
    IReadOnlyList<string> GetDevices();

    /// <summary>デバイスを開く。null なら最初のデバイス（複数の機器を束ねる実装ではすべての機器）。デバイスがない場合は何もしない。</summary>
    void Open(string? deviceName);

    /// <summary>デバイスを閉じる。</summary>
    void Close();
}
