using MusicSoftware.Audio.Abstractions;
using PortAudioSharp;

namespace MusicSoftware.Platform.Mac.Audio;

/// <summary>PortAudio のデバイス1つ分の情報。</summary>
/// <param name="Index">PortAudio の番号</param>
/// <param name="Name">表示名</param>
/// <param name="MaxInputChannels">入力のチャンネル数（0 なら入力なし）</param>
/// <param name="MaxOutputChannels">出力のチャンネル数（0 なら出力なし）</param>
internal sealed record PortAudioDevice(int Index, string Name, int MaxInputChannels, int MaxOutputChannels);

/// <summary>
/// PortAudio のデバイス一覧の扱い。デバイスの ID には名前を使う（PortAudio の番号は抜き差しで変わるため）。
/// </summary>
internal static class PortAudioDevices
{
    private static readonly object InitLock = new();
    private static bool _initialized;

    /// <summary>PortAudio を使えるようにする（最初の1回だけ。アプリの終了まで使い続ける）。</summary>
    public static void EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_initialized)
            {
                return;
            }

            PortAudio.LoadNativeLibrary();
            PortAudio.Initialize();
            _initialized = true;
        }
    }

    /// <summary>PortAudio のデバイスをすべて読む。</summary>
    public static IReadOnlyList<PortAudioDevice> ReadAll()
    {
        EnsureInitialized();
        var list = new List<PortAudioDevice>();
        for (int i = 0; i < PortAudio.DeviceCount; i++)
        {
            DeviceInfo info = PortAudio.GetDeviceInfo(i);
            list.Add(new PortAudioDevice(i, info.name, info.maxInputChannels, info.maxOutputChannels));
        }

        return list;
    }

    /// <summary>出力または入力に使えるデバイスだけの一覧を作る。</summary>
    /// <param name="devices">すべてのデバイス</param>
    /// <param name="defaultIndex">既定のデバイスの番号</param>
    /// <param name="output">出力用か（false なら入力用）</param>
    public static IReadOnlyList<AudioDeviceInfo> ToInfos(IReadOnlyList<PortAudioDevice> devices, int defaultIndex, bool output) =>
        devices
            .Where(d => Channels(d, output) > 0)
            .Select(d => new AudioDeviceInfo(d.Name, d.Name, d.Index == defaultIndex))
            .ToList();

    /// <summary>
    /// 開くデバイスの番号を決める。ID（名前）の指定がなければ既定のデバイス。
    /// 指定の名前のデバイスがない・使えないときは -1。
    /// </summary>
    /// <param name="devices">すべてのデバイス</param>
    /// <param name="id">デバイスID（名前。null は既定）</param>
    /// <param name="defaultIndex">既定のデバイスの番号（PortAudio はないとき負の値）</param>
    /// <param name="output">出力用か（false なら入力用）</param>
    public static int Resolve(IReadOnlyList<PortAudioDevice> devices, string? id, int defaultIndex, bool output)
    {
        if (id is null)
        {
            return defaultIndex >= 0 ? defaultIndex : -1;
        }

        PortAudioDevice? found = devices.FirstOrDefault(d => d.Name == id && Channels(d, output) > 0);
        return found?.Index ?? -1;
    }

    private static int Channels(PortAudioDevice device, bool output) =>
        output ? device.MaxOutputChannels : device.MaxInputChannels;
}
