using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Audio.Midi;

/// <summary>
/// MIDI 入力とステータスバー（<see cref="ShellViewModel"/>）をつなぐ（詳細設計書 2.25、Issue #175）。
/// つないだ・外れたの表示、信号が来たときの印、抜き差しの見張りの開始をまとめる。WPF 版・Mac 版で共通に使う。
/// </summary>
public static class MidiStatusConnector
{
    /// <summary>抜き差しを確かめる間隔</summary>
    public static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(2);

    /// <summary>つなぐ。今の状態を表示し、抜き差しの見張りを始める（<see cref="MidiInputHub"/> のとき）。</summary>
    /// <param name="input">元の MIDI 入力（MIDI コマンドで除く前のもの。コマンドに使った信号でも印を光らせる）</param>
    /// <param name="shell">シェル</param>
    /// <param name="dispatcher">UI スレッド</param>
    /// <returns>Dispose するとつなぎを外し、見張りを止める</returns>
    public static IDisposable Connect(IMidiInput input, ShellViewModel shell, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(dispatcher);

        // 機器の一覧は通知の時点のものを使う（UI スレッドで読み直すと、続けて起きた変化と順番が入れ替わることがある）
        void OnChanged(object? sender, MidiDevicesChangedEventArgs e)
        {
            IReadOnlyList<string> open = input.OpenDevices;
            dispatcher.Post(() => shell.UpdateMidiDevices(open, e.Added, e.Removed));
        }

        void OnMessage(object? sender, MidiMessage message) => shell.PulseMidiActivity();

        input.DevicesChanged += OnChanged;
        input.MessageReceived += OnMessage;
        shell.UpdateMidiDevices(input.OpenDevices, Array.Empty<string>(), Array.Empty<string>());
        var hub = input as MidiInputHub;
        hub?.StartWatching(WatchInterval);
        return new Connection(() =>
        {
            input.DevicesChanged -= OnChanged;
            input.MessageReceived -= OnMessage;
            hub?.StopWatching();
        });
    }

    private sealed class Connection : IDisposable
    {
        private Action? _disconnect;

        public Connection(Action disconnect) => _disconnect = disconnect;

        public void Dispose() => Interlocked.Exchange(ref _disconnect, null)?.Invoke();
    }
}
