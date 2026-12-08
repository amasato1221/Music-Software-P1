using MusicSoftware.Audio.Midi;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Audio.Tests;

/// <summary>MIDI コマンドに使ったメッセージを除いてモードへ渡す受け口の試験。</summary>
public class FilteringMidiInputTests
{
    private sealed class FakeMidiInput : IMidiInput
    {
        public event EventHandler<MidiMessage>? MessageReceived;

        public string? CurrentDevice { get; set; } = "鍵盤";

        public List<string> Calls { get; } = new();

        public bool HasSubscriber => MessageReceived is not null;

        public IReadOnlyList<string> GetDevices() => new[] { "鍵盤", "パッド" };

        public void Open(string? deviceName) => Calls.Add("Open:" + deviceName);

        public void Close() => Calls.Add("Close");

        public void Raise(MidiMessage message) => MessageReceived?.Invoke(this, message);
    }

    private static MidiShortcutFilter CreateFilter(List<string> executed)
    {
        var bindings = new ShortcutBindings(ShortcutCatalog.Create(new[] { ("player", "プレイヤー") }));
        bindings.SetMidi("Player.Mute", new MidiTrigger(MidiTriggerKind.Note, 0, 36));
        var router = new ShortcutRouter(bindings);
        return new MidiShortcutFilter(() => "player", () => router, executed.Add);
    }

    private static MidiMessage Note(int note) => new(MidiMessageType.NoteOn, 0, note, 100, 0, 0);

    [Fact]
    public void 作成_nullは例外() => Assert.Throws<ArgumentNullException>(() => new FilteringMidiInput(null!));

    [Fact]
    public void デバイスの操作は元の入力へ回す()
    {
        var inner = new FakeMidiInput();
        using var input = new FilteringMidiInput(inner);
        Assert.Equal("鍵盤", input.CurrentDevice);
        Assert.Equal(2, input.GetDevices().Count);
        input.Open("パッド");
        input.Close();
        Assert.Equal(new[] { "Open:パッド", "Close" }, inner.Calls);
    }

    [Fact]
    public void 判定なし_全部そのまま渡す_購読者なしでも例外にならない()
    {
        var inner = new FakeMidiInput();
        using var input = new FilteringMidiInput(inner);
        inner.Raise(Note(36));
        var received = new List<MidiMessage>();
        input.MessageReceived += (_, m) => received.Add(m);
        inner.Raise(Note(36));
        Assert.Single(received);
    }

    [Fact]
    public void 判定あり_コマンドに使ったメッセージは渡さない()
    {
        var inner = new FakeMidiInput();
        var executed = new List<string>();
        using var input = new FilteringMidiInput(inner) { Filter = CreateFilter(executed) };
        var received = new List<MidiMessage>();
        input.MessageReceived += (_, m) => received.Add(m);

        inner.Raise(Note(36));
        inner.Raise(Note(60));
        Assert.Equal(new[] { 60 }, received.Select(m => m.Data1));
        Assert.Equal(new[] { "Player.Mute" }, executed);
    }

    [Fact]
    public void 解放_元の入力の購読をやめる_2回目は何もしない()
    {
        var inner = new FakeMidiInput();
        var input = new FilteringMidiInput(inner);
        Assert.True(inner.HasSubscriber);
        input.Dispose();
        Assert.False(inner.HasSubscriber);
        input.Dispose();
    }

    [Theory]
    [InlineData(MidiMessageType.NoteOn, MidiShortcutEventKind.NoteOn)]
    [InlineData(MidiMessageType.NoteOff, MidiShortcutEventKind.NoteOff)]
    [InlineData(MidiMessageType.ControlChange, MidiShortcutEventKind.ControlChange)]
    [InlineData(MidiMessageType.PitchBend, MidiShortcutEventKind.Other)]
    [InlineData(MidiMessageType.ProgramChange, MidiShortcutEventKind.Other)]
    public void 種類の変換(MidiMessageType type, MidiShortcutEventKind expected) =>
        Assert.Equal(expected, FilteringMidiInput.ToShortcutKind(type));
}
