using MusicSoftware.Recorder.Effects.Plugins;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Platform;

/// <summary>ごみ箱へ移動する（Windows の実装は画面側のプロジェクトにある）。</summary>
public interface IRecycleBin
{
    /// <summary>ファイルをごみ箱へ移動する。</summary>
    void MoveToRecycleBin(string path);
}

/// <summary>開いた音声ファイル。Dispose でファイルを閉じる。</summary>
public interface IAudioFile : IDisposable
{
    /// <summary>float のサンプル</summary>
    ISampleProvider Samples { get; }

    /// <summary>長さ</summary>
    TimeSpan TotalTime { get; }
}

/// <summary>音声ファイルを開く（Windows では MP3 なども開ける実装を画面側から渡す）。</summary>
public interface IAudioFileOpener
{
    /// <summary>「ファイルを開く」ダイアログのフィルター</summary>
    string DialogFilter { get; }

    /// <summary>開く。開けない場合は例外。</summary>
    IAudioFile Open(string path);

    /// <summary>長さを調べる。調べられない場合は null。</summary>
    TimeSpan? TryGetDuration(string path);
}

/// <summary>MP3 に変換する（Windows の Media Foundation を使う実装は画面側にある）。</summary>
public interface IMp3Encoder
{
    /// <summary>この環境で使えるか</summary>
    bool IsAvailable { get; }

    /// <summary>WAV を MP3 に変換して保存する。</summary>
    void Encode(string wavPath, string mp3Path, int bitrateKbps);
}

/// <summary>WAV だけを開ける実装（どの OS でも動く。テストと、Windows 以外の既定値に使う）。</summary>
public sealed class WaveFileOpener : IAudioFileOpener
{
    /// <inheritdoc />
    public string DialogFilter => "WAV ファイル|*.wav";

    /// <inheritdoc />
    public IAudioFile Open(string path)
    {
        var reader = new WaveFileReader(path);
        try
        {
            return new Handle(reader, reader.ToSampleProvider(), reader.TotalTime);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public TimeSpan? TryGetDuration(string path)
    {
        try
        {
            using var reader = new WaveFileReader(path);
            return reader.TotalTime;
        }
        catch (Exception)
        {
            // 長さは表示用なので、どんな理由で読めなくても「不明」にする
            return null;
        }
    }

    private sealed class Handle(IDisposable owner, ISampleProvider samples, TimeSpan totalTime) : IAudioFile
    {
        public ISampleProvider Samples => samples;

        public TimeSpan TotalTime => totalTime;

        public void Dispose() => owner.Dispose();
    }
}

/// <summary>ごみ箱が使えない環境用（削除しようとすると例外）。</summary>
public sealed class UnsupportedRecycleBin : IRecycleBin
{
    /// <inheritdoc />
    public void MoveToRecycleBin(string path) => throw new NotSupportedException("この環境ではごみ箱へ移動できません。");
}

/// <summary>MP3 変換が使えない環境用。</summary>
public sealed class UnsupportedMp3Encoder : IMp3Encoder
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public void Encode(string wavPath, string mp3Path, int bitrateKbps) => throw new NotSupportedException("この環境では MP3 に変換できません。");
}

/// <summary>録音モードが使う、OS に依存するサービスと保存場所のまとめ。</summary>
public sealed class RecorderPlatform
{
    /// <summary>ファイル操作</summary>
    public required IRecorderFileSystem FileSystem { get; init; }

    /// <summary>ごみ箱</summary>
    public required IRecycleBin RecycleBin { get; init; }

    /// <summary>音声ファイルを開く</summary>
    public required IAudioFileOpener FileOpener { get; init; }

    /// <summary>MP3 変換</summary>
    public required IMp3Encoder Mp3Encoder { get; init; }

    /// <summary>今の日時（テストで固定するため）</summary>
    public required Func<DateTime> Clock { get; init; }

    /// <summary>録音フォルダの既定値（ミュージック\MusicSoftwareP1\録音）</summary>
    public required string DefaultRecordingFolder { get; init; }

    /// <summary>エフェクトのプリセットの保存先（%APPDATA%\MusicSoftwareP1\presets\effects）</summary>
    public required string PresetFolder { get; init; }

    /// <summary>VST3 プラグインのホスト（既定は「使えない」。Windows では画面側が差し替える）</summary>
    public IVst3Host Vst3Host { get; init; } = UnsupportedVst3Host.Instance;

    /// <summary>チューナーの解析を実行する場所（null はスレッドプール。テストでは同期実行にする）</summary>
    public Action<Action>? TunerScheduler { get; init; }

    /// <summary>
    /// どの OS でも動く既定の構成（WAV のみ、ごみ箱・MP3 は使えない）。
    /// Windows では画面側のプロジェクトがごみ箱・MP3・各種形式の読み込みを差し替える。
    /// </summary>
    public static RecorderPlatform CreateDefault() => new()
    {
        FileSystem = PhysicalRecorderFileSystem.Instance,
        RecycleBin = new UnsupportedRecycleBin(),
        FileOpener = new WaveFileOpener(),
        Mp3Encoder = new UnsupportedMp3Encoder(),
        Clock = () => DateTime.Now,
        DefaultRecordingFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "MusicSoftwareP1", "録音"),
        PresetFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicSoftwareP1", "presets", "effects"),
    };
}
