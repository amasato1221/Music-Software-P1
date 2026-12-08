using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Effects.Plugins;
using MusicSoftware.Recorder.Platform;
using NAudio.Wave;

namespace MusicSoftware.Recorder.Processing;

/// <summary>既存の音声ファイルにエフェクトをかけて WAV で保存する（中断・進捗つき）。</summary>
public sealed class FileEffectProcessor
{
    private const int BlockFrames = 4096;

    private readonly IAudioFileOpener _opener;
    private readonly IRecorderFileSystem _files;
    private readonly IVst3Host _vst3Host;

    /// <summary>作成する。</summary>
    /// <param name="opener">音声ファイルを開く</param>
    /// <param name="files">ファイル操作</param>
    /// <param name="vst3Host">VST3 プラグインのホスト（null は使えない環境）</param>
    public FileEffectProcessor(IAudioFileOpener opener, IRecorderFileSystem files, IVst3Host? vst3Host = null)
    {
        _opener = opener ?? throw new ArgumentNullException(nameof(opener));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _vst3Host = vst3Host ?? UnsupportedVst3Host.Instance;
    }

    /// <summary>裏のスレッドで処理する。</summary>
    public Task ProcessAsync(string sourcePath, string destinationPath, IReadOnlyList<EffectState> effects, int bitDepth, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => Process(sourcePath, destinationPath, effects, bitDepth, progress, cancellationToken), cancellationToken);

    /// <summary>
    /// 処理する。エフェクトは effects から新しく作る（モニター中のエフェクトとは別）。
    /// 残響などが消えるまでの分（最大10秒）を末尾に足す。失敗・中止したときは作りかけのファイルを消す。
    /// VST3 プラグインはファイルのサンプリング周波数で読み込み、読み込めなければ InvalidOperationException。
    /// </summary>
    /// <param name="progress">0～1 の進み具合</param>
    public void Process(string sourcePath, string destinationPath, IReadOnlyList<EffectState> effects, int bitDepth, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(effects);
        if (bitDepth != 16 && bitDepth != 24)
        {
            throw new ArgumentOutOfRangeException(nameof(bitDepth), "16 か 24 を指定してください。");
        }

        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("元のファイルと同じ名前には保存できません。", nameof(destinationPath));
        }

        cancellationToken.ThrowIfCancellationRequested();
        using IAudioFile file = _opener.Open(sourcePath);
        WaveFormat format = file.Samples.WaveFormat;
        var chain = new EffectChain();
        chain.ReplaceAll(EffectChainSerializer.CreateEffects(effects, _vst3Host));
        try
        {
            IReadOnlyList<string> failures = chain.LoadPlugins(format.SampleRate);
            if (failures.Count > 0)
            {
                throw new InvalidOperationException("VST3 プラグインを読み込めませんでした。\n" + string.Join("\n", failures));
            }

            Write(file, format, chain, destinationPath, bitDepth, progress, cancellationToken);
        }
        finally
        {
            chain.DisposeEffects();
        }
    }

    private void Write(IAudioFile file, WaveFormat format, EffectChain chain, string destinationPath, int bitDepth, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        long sourceFrames = (long)(file.TotalTime.TotalSeconds * format.SampleRate);
        long tailFrames = (long)(Math.Min(10, chain.TailSeconds) * format.SampleRate);
        long totalFrames = Math.Max(1, sourceFrames + tailFrames);

        bool completed = false;
        try
        {
            using (Stream stream = _files.Create(destinationPath))
            using (var writer = new WaveFileWriter(stream, new WaveFormat(format.SampleRate, bitDepth, format.Channels)))
            {
                var buffer = new float[BlockFrames * format.Channels];
                long done = 0;
                long tailLeft = tailFrames * format.Channels;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = file.Samples.Read(buffer);
                    if (read == 0)
                    {
                        // 入力が終わったら、余韻の分だけ無音を通す
                        if (tailLeft <= 0)
                        {
                            break;
                        }

                        read = (int)Math.Min(buffer.Length, tailLeft);
                        Array.Clear(buffer, 0, read);
                        tailLeft -= read;
                    }

                    chain.Process(buffer.AsSpan(0, read), format.SampleRate, format.Channels);
                    writer.WriteSamples(buffer, 0, read);
                    done += read / format.Channels;
                    progress?.Report(Math.Min(1.0, done / (double)totalFrames));
                }
            }

            progress?.Report(1.0);
            completed = true;
        }
        finally
        {
            if (!completed)
            {
                TryDelete(destinationPath);
            }
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            _files.Delete(path);
        }
        catch (Exception)
        {
            // 後始末なので、消せなくても元の例外（中止・書き込み失敗など）を優先する
        }
    }
}
