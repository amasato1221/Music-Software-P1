namespace MusicSoftware.Audio.Midi;

/// <summary>
/// MIDI キーボードの入力。表示中のモードだけが受け取れるよう、購読はモードの切替（OnActivated / OnDeactivated）に合わせて行う。
/// </summary>
public interface IMidiInput
{
    /// <summary>メッセージを受け取ったときに発生する（音声とは別のスレッドから呼ばれる）。</summary>
    event EventHandler<MidiMessage>? MessageReceived;

    /// <summary>開いているデバイス名（閉じているときは null）</summary>
    string? CurrentDevice { get; }

    /// <summary>MIDI 入力デバイス名の一覧</summary>
    IReadOnlyList<string> GetDevices();

    /// <summary>デバイスを開く。null なら最初のデバイス。デバイスがない場合は何もしない。</summary>
    void Open(string? deviceName);

    /// <summary>デバイスを閉じる。</summary>
    void Close();
}
