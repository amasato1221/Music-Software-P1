using System.IO;
using System.Runtime.InteropServices;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Recorder.Platform;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Views.Platform;

/// <summary>Windows 用の構成（ごみ箱、Media Foundation による MP3 変換、MP3 などの読み込み、VST3 プラグイン）を作る。</summary>
public static class WindowsRecorderPlatform
{
    /// <summary>作る。</summary>
    /// <param name="vst3Host">VST3 ホスト（全モード共通のもの。<see cref="MusicSoftware.Audio.Modes.ModeContext.Vst3Host"/>）</param>
    public static RecorderPlatform Create(IVst3Host vst3Host)
    {
        RecorderPlatform defaults = RecorderPlatform.CreateDefault();
        return new RecorderPlatform
        {
            FileSystem = defaults.FileSystem,
            RecycleBin = new ShellRecycleBin(),
            FileOpener = new MediaFoundationAudioFileOpener(),
            Mp3Encoder = new MediaFoundationMp3Encoder(),
            Clock = defaults.Clock,
            DefaultRecordingFolder = defaults.DefaultRecordingFolder,
            PresetFolder = defaults.PresetFolder,
            Vst3Host = vst3Host,
        };
    }
}

/// <summary>シェルの機能（SHFileOperation）でごみ箱へ移動する。</summary>
internal sealed class ShellRecycleBin : IRecycleBin
{
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    public void MoveToRecycleBin(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("ファイルが見つかりません。", path);
        }

        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = Path.GetFullPath(path) + "\0\0",   // 二重の NUL で終わる一覧
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        int result = SHFileOperation(ref op);
        if (result != 0 || op.fAnyOperationsAborted)
        {
            throw new IOException($"ごみ箱へ移動できませんでした（コード {result}）。");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}

/// <summary>NAudio の AudioFileReader（WAV / MP3 / AIFF、その他は Media Foundation）で開く。</summary>
internal sealed class MediaFoundationAudioFileOpener : IAudioFileOpener
{
    public string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.wma;*.aiff;*.aif|すべてのファイル|*.*";

    public IAudioFile Open(string path)
    {
        var reader = new AudioFileReader(path);
        return new Handle(reader);
    }

    public TimeSpan? TryGetDuration(string path)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            return reader.TotalTime;
        }
        catch (Exception)
        {
            // 長さは表示用なので、どんな理由で読めなくても「不明」にする
            return null;
        }
    }

    private sealed class Handle(AudioFileReader reader) : IAudioFile
    {
        public ISampleProvider Samples => reader;

        public TimeSpan TotalTime => reader.TotalTime;

        public void Dispose() => reader.Dispose();
    }
}

/// <summary>Windows の Media Foundation で MP3 に変換する（16bit に変換してから渡す）。</summary>
internal sealed class MediaFoundationMp3Encoder : IMp3Encoder
{
    private bool? _available;

    public bool IsAvailable => _available ??= CheckAvailable();

    public void Encode(string wavPath, string mp3Path, int bitrateKbps)
    {
        MediaFoundationApi.Startup();
        using var reader = new AudioFileReader(wavPath);
        IWaveProvider pcm16 = reader.ToWaveProvider16();
        MediaFoundationEncoder.EncodeToMp3(pcm16, mp3Path, bitrateKbps * 1000);
    }

    private static bool CheckAvailable()
    {
        try
        {
            MediaFoundationApi.Startup();
            return MediaFoundationEncoder.SelectMediaType(AudioSubtypes.MFAudioFormat_MP3, new WaveFormat(44100, 2), 192000) is not null;
        }
        catch (Exception)
        {
            // Media Foundation がない Windows（N エディションなど）では使えない
            return false;
        }
    }
}
