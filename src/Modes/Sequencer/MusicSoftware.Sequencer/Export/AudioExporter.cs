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
    double LimiterReductionDb)
{
    /// <summary>曲の情報（タグ）を書き込めたか（書き込む情報がなかったときは false）</summary>
    public bool TagsWritten { get; init; }

    /// <summary>書き出したファイルの周波数</summary>
    public int SampleRate { get; init; } = ExportOptions.InternalSampleRate;
}

/// <summary>ファイルを1つ書いた結果。</summary>
/// <param name="Frames">書いたフレーム数（書き出した周波数で）</param>
/// <param name="TagsWritten">曲の情報を書き込めたか</param>
internal readonly record struct WriteResult(long Frames, bool TagsWritten);

/// <summary>
/// シーケンサーの曲を音声ファイルに書き出す（ミックス全体・ステム、WAV/AIFF/MP3、ディザ、マスタリング補助、
/// 時間の範囲・周波数・余韻・曲の情報）。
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

    /// <summary>曲のテンポに合わせるクリップの伸び縮みの結果を覚える部品（再生と同じものを渡すと、作った音を使い回せる。Issue #166）</summary>
    public ClipStretchCache Stretch { get; init; } = new();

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

    /// <summary>
    /// 書き出すフレーム数（中の 48kHz で）を求める：範囲の長さ＋余韻。
    /// </summary>
    /// <exception cref="ArgumentException">範囲が使えない（ループ範囲がない・小節がおかしい）</exception>
    public static long CalculateFrames(SequencerProject project, ExportRange range, double tailSeconds)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(range);
        TickRange ticks = ResolveRange(project, range);
        var clock = new TransportClock(SampleRate);
        clock.Apply(project);
        long length = clock.TicksToSamples(ticks.EndTick) - clock.TicksToSamples(ticks.StartTick);
        return Math.Max(0, length) + (long)(TailOf(tailSeconds) * SampleRate);
    }

    /// <summary>ミックス全体を書き出す。</summary>
    public MixExportResult ExportMix(SequencerProject project, string path, ExportOptions options, IProgress<double>? progress, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        CheckOptions(project, options);
        return WithOutput(path, temp =>
        {
            if (options.Mastering is null)
            {
                var meter = new LoudnessMeter(SampleRate);
                WriteResult written = WriteTo(temp, options, options.Tags, sink => Render(project, null, Tee(meter, sink), Scale(progress, 0, 1), token, options.Range, options.TailSeconds));
                return new MixExportResult(path, written.Frames, meter.GetResult(), null, null, 0, 0, 0) { TagsWritten = written.TagsWritten, SampleRate = options.SampleRate };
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
        CheckOptions(project, options);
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
    private WriteResult WriteStem(SequencerProject project, int index, string path, ExportOptions options, IProgress<double>? progress, CancellationToken token) =>
        WriteTo(path, options, options.Tags?.ForStem(project.Tracks[index].Name), sink => Render(project, index, sink, progress, token, options.Range, options.TailSeconds));

    /// <summary>
    /// 曲を回して float（ステレオ交互）を渡す。onlyTrack を指定するとそのトラックだけ鳴らす（ステム用）。
    /// 長さはステムでも曲全体と同じにする（並べたときに頭がそろうように）。
    /// 範囲を指定すると、その始まりから鳴らし、終わりより後の音は鳴らさない（<see cref="ExportRange.Trim"/>）。
    /// </summary>
    /// <param name="project">曲</param>
    /// <param name="onlyTrack">ステムにするトラック（null ならミックス）</param>
    /// <param name="sink">音を受け取る</param>
    /// <param name="progress">進捗</param>
    /// <param name="token">中断</param>
    /// <param name="range">時間の範囲（null なら曲全体）</param>
    /// <param name="tailSeconds">終わりの後の余韻（秒）</param>
    /// <returns>フレーム数</returns>
    internal long Render(SequencerProject project, int? onlyTrack, Action<Span<float>> sink, IProgress<double>? progress, CancellationToken token, ExportRange? range = null, double tailSeconds = WavExporter.TailSeconds)
    {
        range ??= ExportRange.Whole;
        long total = CalculateFrames(project, range, tailSeconds);
        TickRange ticks = ResolveRange(project, range);
        SequencerProject source = range.Kind == ExportRangeKind.Whole ? project : ExportRange.Trim(project, ticks);
        if (onlyTrack is int only)
        {
            // 写しを作り、ミュートを外して対象だけソロにする
            source = ReferenceEquals(source, project) ? ProjectSerializer.Deserialize(ProjectSerializer.Serialize(project)) : source;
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
            // 曲のテンポに合わせるクリップは、書き出しではその場で伸び縮みさせる（Issue #166）
            Model.TempoMap map = source.BuildTempoMap();
            player.SetSnapshot(PlaybackSnapshot.Build(source, synths, ignoreLoop: true, clipData: Clips.Get, stretched: (c, d) => Stretch.GetOrRender(c, d, map, token)));
            player.Start(ticks.StartTick);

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
                int percent = (int)(done * 100 / Math.Max(1, total));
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
    public RenderedMix RenderForMastering(SequencerProject project, IProgress<double>? progress, CancellationToken token) =>
        RenderForMastering(project, progress, token, ExportRange.Whole, WavExporter.TailSeconds);

    /// <summary>範囲と余韻を指定して、曲を回して作業用ファイルに書きながら解析する。</summary>
    internal RenderedMix RenderForMastering(SequencerProject project, IProgress<double>? progress, CancellationToken token, ExportRange range, double tailSeconds)
    {
        ArgumentNullException.ThrowIfNull(project);
        string raw = NewTempPath();
        try
        {
            var meter = new LoudnessMeter(SampleRate);
            using (var writer = new WaveFileWriter(raw, WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2)))
            {
                Render(project, null, Tee(meter, block => writer.WriteSamples(block.ToArray(), 0, block.Length)), progress, token, range, tailSeconds);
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
            using RenderedMix raw = RenderForMastering(project, Scale(progress, 0, 0.5), token, options.Range, options.TailSeconds);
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
            WriteResult written = WriteTo(output, options, options.Tags, sink =>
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

            return new MixExportResult(output, written.Frames, analysis, after.GetResult(), plan, makeup, chain.CompReductionDb, chain.LimiterReductionDb)
            {
                TagsWritten = written.TagsWritten,
                SampleRate = options.SampleRate,
            };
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
    /// 形式に合わせて書き出す。周波数が 48kHz 以外なら、書く直前に変換する（ディザは変換の後）。
    /// MP3 は 16bit の WAV を作業用に書いてから変換する。最後に曲の情報を書き込む。
    /// </summary>
    /// <param name="path">書き先（呼び出し元が用意した作業用の名前。本来の拡張子で終わる）</param>
    /// <param name="options">設定</param>
    /// <param name="tags">曲の情報（null なら書かない）</param>
    /// <param name="produce">sink に float（48kHz）を渡す処理</param>
    private WriteResult WriteTo(string path, ExportOptions options, AudioTags? tags, Func<Action<Span<float>>, long> produce)
    {
        TpdfDither? dither = options.Dither ? new TpdfDither(DitherSeed) : null;
        bool mp3 = options.Format == AudioFormat.Mp3;
        string pcmPath = mp3 ? NewTempPath() : path;
        try
        {
            long frames;
            using (FileStream stream = File.Create(pcmPath))
            using (var writer = new PcmWriter(stream, options.Format, options.SampleRate, dither))
            {
                var converter = new SampleRateConverter(SampleRate, options.SampleRate);
                Action<Span<float>> write = block => writer.Write(block);
                produce(block => converter.Process(block, write));
                converter.Flush(write);
                frames = writer.FramesWritten;
            }

            if (mp3)
            {
                _mp3.Encode(pcmPath, path, options.Mp3BitrateKbps);
            }

            return new WriteResult(frames, AudioTagWriter.Write(path, tags));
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

    /// <summary>設定を確かめる（MP3 が使えるか・周波数・余韻・範囲）。</summary>
    private void CheckOptions(SequencerProject project, ExportOptions options)
    {
        if (options.Format == AudioFormat.Mp3 && !_mp3.IsAvailable)
        {
            throw new NotSupportedException("この環境では MP3 に変換できません。");
        }

        if (!ExportOptions.SampleRates.Contains(options.SampleRate))
        {
            throw new ArgumentException($"周波数 {options.SampleRate} Hz では書き出せません。", nameof(options));
        }

        if (!double.IsFinite(options.TailSeconds) || options.TailSeconds < 0)
        {
            throw new ArgumentException("余韻の長さが正しくありません。", nameof(options));
        }

        ArgumentNullException.ThrowIfNull(options.Range, nameof(options));
        _ = ResolveRange(project, options.Range);
    }

    /// <summary>範囲を曲に当てはめる。使えなければ例外。</summary>
    private static TickRange ResolveRange(SequencerProject project, ExportRange range) =>
        range.Resolve(project) ?? throw new ArgumentException(
            range.Kind == ExportRangeKind.Loop ? "ループ範囲が決まっていません。" : "書き出す小節の指定が正しくありません。",
            nameof(range));

    /// <summary>余韻の秒数（数でない・負の値は 0）。</summary>
    private static double TailOf(double seconds) => double.IsFinite(seconds) && seconds > 0 ? seconds : 0;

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
