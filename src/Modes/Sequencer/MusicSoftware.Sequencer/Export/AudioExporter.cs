using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Engine;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Export;

/// <summary>ミックス全体の書き出しの結果。</summary>
/// <param name="Path">書き出したファイル</param>
/// <param name="Frames">フレーム数</param>
/// <param name="Before">マスタリング前の解析（かけなかったときは書き出した音の解析）</param>
/// <param name="After">マスタリング後の解析（かけなかったときは null）</param>
/// <param name="Plan">マスタリングの調整内容（かけなかったときは null）</param>
/// <param name="MakeupGainDb">音量の増減（dB）</param>
/// <param name="CompReductionDb">コンプの最大圧縮量（dB）</param>
/// <param name="LimiterReductionDb">リミッターの最大の下げ幅（dB）</param>
public sealed record MixExportResult(
    string Path,
    long Frames,
    AudioAnalysis Before,
    AudioAnalysis? After,
    MasteringPlan? Plan,
    double MakeupGainDb,
    double CompReductionDb,
    double LimiterReductionDb);

/// <summary>
/// シーケンサーの曲を音声ファイルに書き出す（ミックス全体・ステム、WAV/AIFF/MP3、ディザ、マスタリング補助）。
/// リアルタイムより速く回す。失敗・中断したときは書きかけのファイルを残さない。
/// </summary>
public sealed class AudioExporter
{
    private const int BlockFrames = 4096;
    private readonly ISynthesizerFactory _factory;
    private readonly IMp3Encoder _mp3;

    /// <summary>作成する。</summary>
    public AudioExporter(ISynthesizerFactory factory, IMp3Encoder mp3Encoder)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _mp3 = mp3Encoder ?? throw new ArgumentNullException(nameof(mp3Encoder));
    }

    /// <summary>サンプリング周波数</summary>
    public static int SampleRate => WavExporter.SampleRate;

    /// <summary>乱数の種（テストでディザを同じにするため。null なら毎回変わる）</summary>
    public int? DitherSeed { get; init; }

    /// <summary>音声トラックのクリップのファイルを読む部品（再生と同じものを渡すと、読み込み済みの音を使い回せる）</summary>
    public AudioClipLibrary Clips { get; init; } = new(sampleRate: WavExporter.SampleRate);

    /// <summary>作業用ファイルを置くフォルダ（null なら OS の一時フォルダ）</summary>
    public string? TempFolder { get; init; }

    /// <summary>ステムにするトラックの番号（ノートか音声クリップが1つ以上あるトラック。ミュート・ソロは見ない）。</summary>
    public static IReadOnlyList<int> StemTracks(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Enumerable.Range(0, project.Tracks.Count).Where(i => project.Tracks[i].Notes.Count > 0 || project.Tracks[i].Clips.Count > 0).ToList();
    }

    /// <summary>ステムのファイル名（拡張子つき）。Windows で使えない文字は _ にする。</summary>
    public static string StemFileName(string baseName, int trackIndex, string trackName, AudioFormat format)
    {
        string name = $"{baseName}_{trackIndex + 1:00}_{trackName}";
        char[] invalid = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).ToArray();
        var chars = name.Select(c => Array.IndexOf(invalid, c) >= 0 || char.IsControl(c) ? '_' : c).ToArray();
        return new string(chars).Trim() + ExportOptions.ExtensionOf(format);
    }

    /// <summary>ミックス全体を書き出す。</summary>
    public MixExportResult ExportMix(SequencerProject project, string path, ExportOptions options, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        CheckMp3(options.Format);
        return WithOutput(path, temp =>
        {
            if (options.Mastering is null)
            {
                var meter = new LoudnessMeter(SampleRate);
                long frames = WriteTo(temp, options, sink => Render(project, null, Tee(meter, sink), Scale(progress, 0, 1), token));
                return new MixExportResult(path, frames, meter.GetResult(), null, null, 0, 0, 0);
            }

            return Master(project, temp, options, options.Mastering, progress, token) with { Path = path };
        });
    }

    /// <summary>トラックごとに書き出す（マスタリング補助はかけない）。</summary>
    /// <returns>書き出したファイル</returns>
    public IReadOnlyList<string> ExportStems(SequencerProject project, string folder, string baseName, ExportOptions options, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(baseName);
        ArgumentNullException.ThrowIfNull(options);
        CheckMp3(options.Format);
        IReadOnlyList<int> tracks = StemTracks(project);
        var written = new List<string>();
        try
        {
            for (int n = 0; n < tracks.Count; n++)
            {
                int index = tracks[n];
                string path = Path.Combine(folder, StemFileName(baseName, index, project.Tracks[index].Name, options.Format));
                IProgress<double>? part = Scale(progress, (double)n / tracks.Count, (double)(n + 1) / tracks.Count);
                WithOutput(path, temp => WriteStem(project, index, temp, options, part, token));
                written.Add(path);
            }

            progress?.Report(1);
            return written;
        }
        catch
        {
            // 途中で止まったら、それまでに書いたステムも消す（中途半端な組を残さない）
            foreach (string path in written)
            {
                File.Delete(path);
            }

            throw;
        }
    }

    /// <summary>1トラック分を書く。</summary>
    private long WriteStem(SequencerProject project, int index, string path, ExportOptions options, IProgress<double>? progress, CancellationToken token) =>
        WriteTo(path, options, sink => Render(project, index, sink, progress, token));

    /// <summary>
    /// 曲を回して float（ステレオ交互）を渡す。onlyTrack を指定するとそのトラックだけ鳴らす（ステム用）。
    /// 長さはステムでも曲全体と同じにする（並べたときに頭がそろうように）。
    /// </summary>
    /// <returns>フレーム数</returns>
    internal long Render(SequencerProject project, int? onlyTrack, Action<Span<float>> sink, IProgress<double>? progress, CancellationToken token)
    {
        SequencerProject source = project;
        if (onlyTrack is int only)
        {
            // 写しを作り、ミュートを外して対象だけソロにする
            source = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project));
            for (int i = 0; i < source.Tracks.Count; i++)
            {
                source.Tracks[i].Mute = false;
                source.Tracks[i].Solo = i == only;
            }
        }

        var synths = new List<ISynthesizer>();
        try
        {
            foreach (SequencerTrack track in source.Tracks)
            {
                synths.Add(SequencerInstrumentFactory.CreateFor(_factory, track));
            }

            var clock = new TransportClock(SampleRate);
            clock.Apply(source);
            using var player = new SequencePlayer(clock, vst3Host: SequencerInstrumentFactory.HostOf(_factory)) { StopAtEnd = false };
            player.SetSnapshot(PlaybackSnapshot.Build(source, synths, ignoreLoop: true, clipData: Clips.Get));
            player.Start(0);

            long total = WavExporter.CalculateFrames(source);
            var buffer = new float[BlockFrames * 2];
            long done = 0;
            int lastPercent = -1;
            while (done < total)
            {
                token.ThrowIfCancellationRequested();
                int frames = (int)Math.Min(BlockFrames, total - done);
                Span<float> block = buffer.AsSpan(0, frames * 2);
                player.Read(block);
                sink(block);
                done += frames;
                int percent = (int)(done * 100 / total);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Report(percent / 100.0);
                }
            }

            return done;
        }
        finally
        {
            foreach (ISynthesizer synth in synths)
            {
                synth.Dispose();
            }
        }
    }

    /// <summary>
    /// 試聴用・書き出し用：曲を回して作業用ファイルに書きながら解析する（マスタリングの準備の前半）。
    /// 返したものを Dispose すると作業用ファイルを消す。
    /// </summary>
    public RenderedMix RenderForMastering(SequencerProject project, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        string raw = NewTempPath();
        try
        {
            var meter = new LoudnessMeter(SampleRate);
            using (var writer = new WaveFileWriter(raw, WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2)))
            {
                Render(project, null, Tee(meter, block => writer.WriteSamples(block.ToArray(), 0, block.Length)), progress, token);
            }

            return new RenderedMix(raw, meter.GetResult());
        }
        catch
        {
            File.Delete(raw);
            throw;
        }
    }

    /// <summary>
    /// 試聴用：解析済みの音から調整内容を決め、EQ・コンプの後の音量を測って音量合わせを決める（マスタリングの準備の後半）。
    /// 書き出しと同じ計算なので、同じ曲・同じ設定なら書き出しと同じ値になる。
    /// </summary>
    public static MasteringSettings PlanMastering(RenderedMix mix, MasteringOptions options, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(mix);
        ArgumentNullException.ThrowIfNull(options);
        MasteringPlan plan = MasteringPlanner.Plan(mix.Analysis, options);
        var chain = new MasteringChain(SampleRate, plan);
        var middle = new LoudnessMeter(SampleRate);
        Stream(mix.Path, block =>
        {
            chain.Shape(block);
            middle.Add(block);
        }, progress, token);
        return new MasteringSettings(plan, MasteringPlanner.MakeupGainDb(plan.GoalLufs, middle.GetResult().IntegratedLufs));
    }

    /// <summary>
    /// マスタリング補助：①曲を回して解析しながら作業用ファイルへ、②EQ・コンプをかけて音量を測る、
    /// ③目標に合わせて音量を変え、リミッターで上限を守って書き出す。
    /// </summary>
    private MixExportResult Master(SequencerProject project, string output, ExportOptions options, MasteringOptions mastering, IProgress<double>? progress, CancellationToken token)
    {
        string shaped = NewTempPath();
        try
        {
            // ① 書き出しと解析（0～50%）
            using RenderedMix raw = RenderForMastering(project, Scale(progress, 0, 0.5), token);
            AudioAnalysis analysis = raw.Analysis;
            MasteringPlan plan = MasteringPlanner.Plan(analysis, mastering);

            // ② EQ・コンプ（50～75%）
            var chain = new MasteringChain(SampleRate, plan);
            var middle = new LoudnessMeter(SampleRate);
            using (var writer = new WaveFileWriter(shaped, WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2)))
            {
                Stream(raw.Path, block =>
                {
                    chain.Shape(block);
                    middle.Add(block);
                    writer.WriteSamples(block.ToArray(), 0, block.Length);
                }, Scale(progress, 0.5, 0.75), token);
            }

            // ③ 音量合わせとリミッター（75～100%）
            double makeup = MasteringPlanner.MakeupGainDb(plan.GoalLufs, middle.GetResult().IntegratedLufs);
            chain.MakeupGainDb = makeup;
            var after = new LoudnessMeter(SampleRate);
            long frames = WriteTo(output, options, sink =>
            {
                int skip = chain.Latency;
                long count = Stream(shaped, block =>
                {
                    chain.Finish(block);

                    // 先読みで遅れた分は頭を捨てて、最後に Flush で足す
                    int drop = Math.Min(skip, block.Length / 2);
                    skip -= drop;
                    Span<float> rest = block[(drop * 2)..];
                    after.Add(rest);
                    sink(rest);
                }, Scale(progress, 0.75, 1), token);
                float[] tail = chain.Flush();
                after.Add(tail);
                sink(tail);
                return count;
            });

            return new MixExportResult(output, frames, analysis, after.GetResult(), plan, makeup, chain.CompReductionDb, chain.LimiterReductionDb);
        }
        finally
        {
            File.Delete(shaped);
        }
    }

    /// <summary>作業用ファイルを読みながら、ブロックごとに渡す。</summary>
    /// <returns>フレーム数</returns>
    private static long Stream(string path, Action<Span<float>> action, IProgress<double>? progress, CancellationToken token)
    {
        using var reader = new WaveFileReader(path);
        ISampleProvider samples = reader.ToSampleProvider();
        long total = Math.Max(1, reader.SampleCount);
        var buffer = new float[BlockFrames * 2];
        long done = 0;
        int read;
        while ((read = samples.Read(buffer.AsSpan())) > 0)
        {
            token.ThrowIfCancellationRequested();
            action(buffer.AsSpan(0, read));
            done += read / 2;
            progress?.Report(Math.Min(1, (double)done / total));
        }

        return done;
    }

    /// <summary>
    /// 形式に合わせて書き出す。MP3 は 16bit の WAV を作業用に書いてから変換する。
    /// </summary>
    /// <param name="path">書き先（呼び出し元が用意した .tmp）</param>
    /// <param name="options">設定</param>
    /// <param name="produce">sink に float を渡し、フレーム数を返す処理</param>
    private long WriteTo(string path, ExportOptions options, Func<Action<Span<float>>, long> produce)
    {
        TpdfDither? dither = options.Dither ? new TpdfDither(DitherSeed) : null;
        bool mp3 = options.Format == AudioFormat.Mp3;
        string pcmPath = mp3 ? NewTempPath() : path;
        try
        {
            long frames;
            using (FileStream stream = File.Create(pcmPath))
            using (var writer = new PcmWriter(stream, options.Format, SampleRate, dither))
            {
                frames = produce(block => writer.Write(block));
            }

            if (mp3)
            {
                _mp3.Encode(pcmPath, path, options.Mp3BitrateKbps);
            }

            return frames;
        }
        finally
        {
            if (mp3)
            {
                File.Delete(pcmPath);
            }
        }
    }

    /// <summary>作業用の名前に書いてから置き換える。失敗したら作業用のファイルを消す。</summary>
    private static T WithOutput<T>(string path, Func<string, T> write)
    {
        string temp = TempPathFor(path);
        try
        {
            T result = write(temp);
            File.Move(temp, path, overwrite: true);
            return result;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>
    /// 書きかけのファイルの名前（例：曲.mp3 → 曲.mp3.tmp.mp3）。
    /// Windows の MP3 変換（Media Foundation）は拡張子で形式を決めるため、本来の拡張子で終わらせる
    /// （「.tmp」で終わると「この拡張子用のシンク ライターを作成できません」で失敗する）。
    /// </summary>
    internal static string TempPathFor(string path) => path + ".tmp" + Path.GetExtension(path);

    private void CheckMp3(AudioFormat format)
    {
        if (format == AudioFormat.Mp3 && !_mp3.IsAvailable)
        {
            throw new NotSupportedException("この環境では MP3 に変換できません。");
        }
    }

    private string NewTempPath() => Path.Combine(TempFolder ?? Path.GetTempPath(), $"msseq_{Guid.NewGuid():N}.wav");

    private static Action<Span<float>> Tee(LoudnessMeter meter, Action<Span<float>> sink) => block =>
    {
        meter.Add(block);
        sink(block);
    };

    private static IProgress<double>? Scale(IProgress<double>? progress, double from, double to) =>
        progress is null ? null : new ScaledProgress(progress, from, to);

    private sealed class ScaledProgress(IProgress<double> inner, double from, double to) : IProgress<double>
    {
        public void Report(double value) => inner.Report(from + ((to - from) * value));
    }
}

/// <summary>マスタリングの準備で曲を鳴らした結果（作業用ファイルと解析）。Dispose で作業用ファイルを消す。</summary>
public sealed class RenderedMix : IDisposable
{
    /// <summary>作成する。</summary>
    /// <param name="path">作業用ファイル（32bit 浮動小数のステレオ WAV）</param>
    /// <param name="analysis">解析の結果</param>
    public RenderedMix(string path, AudioAnalysis analysis)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        Analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
    }

    /// <summary>作業用ファイル</summary>
    public string Path { get; }

    /// <summary>解析の結果（マスタリング前）</summary>
    public AudioAnalysis Analysis { get; }

    /// <inheritdoc />
    public void Dispose() => File.Delete(Path);
}
