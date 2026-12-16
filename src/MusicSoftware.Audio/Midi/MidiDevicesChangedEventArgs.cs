namespace MusicSoftware.Audio.Midi;

/// <summary>MIDI 入力デバイスがつながった・外れたときの内容。</summary>
public sealed class MidiDevicesChangedEventArgs : EventArgs
{
    /// <summary>作成する。</summary>
    /// <param name="added">新しく開いたデバイス名</param>
    /// <param name="removed">閉じた（外れた）デバイス名</param>
    public MidiDevicesChangedEventArgs(IReadOnlyList<string> added, IReadOnlyList<string> removed)
    {
        Added = added ?? throw new ArgumentNullException(nameof(added));
        Removed = removed ?? throw new ArgumentNullException(nameof(removed));
    }

    /// <summary>新しく開いたデバイス名</summary>
    public IReadOnlyList<string> Added { get; }

    /// <summary>閉じた（外れた）デバイス名</summary>
    public IReadOnlyList<string> Removed { get; }
}
