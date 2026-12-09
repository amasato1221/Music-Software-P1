using MusicSoftware.Audio.Platform;
using MusicSoftware.Core.PhoneImport;
using NAudio.Wave;

namespace MusicSoftware.Platform.Mac.Files;

/// <summary>
/// Mac の音声ファイルの読み込み。WAV・AIFF はそのまま読み、それ以外（MP3・M4A など）は
/// afconvert で一時的な WAV に変えてから読む（一時ファイルは閉じたときに消す）。
/// </summary>
public sealed class MacAudioFileReaders : BasicAudioFileReaders
{
    private readonly Afconvert _afconvert;
    private readonly string _tempFolder;

    /// <summary>作成する。</summary>
    /// <param name="afconvert">変換</param>
    /// <param name="tempFolder">一時的な WAV を置くフォルダ</param>
    public MacAudioFileReaders(Afconvert afconvert, string tempFolder)
    {
        _afconvert = afconvert ?? throw new ArgumentNullException(nameof(afconvert));
        _tempFolder = tempFolder ?? throw new ArgumentNullException(nameof(tempFolder));
    }

    /// <inheritdoc />
    public override string DialogFilter => "音声ファイル|*.wav;*.mp3;*.flac;*.m4a;*.aac;*.aiff;*.aif;*.caf|すべてのファイル|*.*";

    /// <inheritdoc />
    protected override WaveStream Open(string path)
    {
        if (IsWave(path) || IsAiff(path))
        {
            return base.Open(path);
        }

        Directory.CreateDirectory(_tempFolder);
        string temp = Path.Combine(_tempFolder, $"decode-{Guid.NewGuid():N}.wav");
        _afconvert.ConvertToWav(path, temp, Afconvert.WavSampleFormat.Float32);
        try
        {
            return new TempFileWaveStream(temp);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}

/// <summary>一時的な WAV を読み、閉じたときに消す。</summary>
internal sealed class TempFileWaveStream : WaveStream
{
    private readonly WaveFileReader _reader;
    private readonly string _path;

    /// <summary>作成する。</summary>
    public TempFileWaveStream(string path)
    {
        _path = path;
        _reader = new WaveFileReader(path);
    }

    /// <inheritdoc />
    public override WaveFormat WaveFormat => _reader.WaveFormat;

    /// <inheritdoc />
    public override long Length => _reader.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _reader.Position;
        set => _reader.Position = value;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => _reader.Read(buffer, offset, count);

    /// <inheritdoc />
    public override int Read(Span<byte> buffer) => _reader.Read(buffer);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _reader.Dispose();
            File.Delete(_path);
        }

        base.Dispose(disposing);
    }
}

/// <summary>スマホから受け取った m4a・aac などを afconvert で WAV（16bit）に変える。</summary>
public sealed class AfconvertWavConverter : IAudioFileConverter
{
    private readonly Afconvert _afconvert;

    /// <summary>作成する。</summary>
    public AfconvertWavConverter(Afconvert afconvert)
    {
        _afconvert = afconvert ?? throw new ArgumentNullException(nameof(afconvert));
    }

    /// <inheritdoc />
    public void ConvertToWav(string source, string destination) =>
        _afconvert.ConvertToWav(source, destination, Afconvert.WavSampleFormat.Int16);
}
