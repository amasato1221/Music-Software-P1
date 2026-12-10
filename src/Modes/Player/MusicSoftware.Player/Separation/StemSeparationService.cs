using System.Text;
using MusicSoftware.Player.Playback;
using NAudio.Wave;

namespace MusicSoftware.Player.Separation;

/// <summary>分離の結果（パートとファイルの組）。</summary>
/// <param name="Folder">保存したフォルダ</param>
/// <param name="Files">パートごとのファイル（モデルの出力の順）</param>
/// <param name="VocalsMerged">ボーカルを「その他」にまとめて3つで保存したか（ボーカルなし、または自動判定でボーカルが見つからなかった）</param>
public sealed record StemSeparationResult(string Folder, IReadOnlyList<(StemKind Kind, string Path)> Files, bool VocalsMerged = false);

/// <summary>
/// 曲を4パート（ボーカルなしなら3パート）に分けて WAV に保存する処理と、保存先の名前の決め方、パートを混ぜた書き出し。
/// 画面には依存しない（ViewModel から裏のスレッドで呼ぶ）。
/// </summary>
public sealed class StemSeparationService : IDisposable
{
    /// <summary>自動判定のとき、「その他＋ボーカル」を一時的に書くファイル名（分離が終わると消すか other.wav にする）</summary>
    public const string MergedTempFileName = "other+vocals.tmp.wav";

    private readonly StemSeparationDependencies _deps;
    private readonly object _modelLock = new();
    private IStemModel? _model;

    /// <summary>作成する。</summary>
    public StemSeparationService(StemSeparationDependencies deps)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
    }

    /// <summary>
    /// 保存先の中に、曲名のフォルダ名を決める（使えない文字は「_」、同じ名前があれば「 (2)」「 (3)」…）。
    /// </summary>
    public string MakeOutputFolder(string saveFolder, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        string name = SanitizeName(Path.GetFileNameWithoutExtension(sourcePath));
        string folder = Path.Combine(saveFolder, name);
        for (int i = 2; _deps.DirectoryExists(folder); i++)
        {
            folder = Path.Combine(saveFolder, $"{name} ({i})");
        }

        return folder;
    }

    /// <summary>フォルダ名に使えない文字を「_」にする（空・ドットだけなら「曲」）。</summary>
    internal static string SanitizeName(string name)
    {
        const string invalid = "\\/:*?\"<>|";
        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            builder.Append(char.IsControl(c) || invalid.Contains(c) ? '_' : c);
        }

        string result = builder.ToString().Trim().TrimEnd('.');
        return result.Length == 0 ? "曲" : result;
    }

    /// <summary>
    /// 分離して保存する（時間がかかるので裏のスレッドで呼ぶ）。失敗・中止したときは書きかけのファイルを消す。
    /// </summary>
    /// <param name="sourcePath">分離する曲</param>
    /// <param name="outputFolder">保存するフォルダ（無ければ作る）</param>
    /// <param name="progress">進み具合（0～1）。曲の長さが分からなければ呼ばない。</param>
    /// <param name="cancellationToken">中止</param>
    /// <param name="vocalMode">ボーカルの扱い（省略時は「あり」＝いつも4つ）</param>
    public StemSeparationResult Separate(
        string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken, StemVocalMode vocalMode = StemVocalMode.Present)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFolder);

        // 分離中にモデルを破棄しないよう、分離の間はモデルの鍵を持つ（Dispose は分離が止まるまで待つ）
        lock (_modelLock)
        {
            return SeparateCore(sourcePath, outputFolder, progress, cancellationToken, vocalMode);
        }
    }

    private StemSeparationResult SeparateCore(
        string sourcePath, string outputFolder, Action<double>? progress, CancellationToken cancellationToken, StemVocalMode vocalMode)
    {
        IStemModel model = GetModel();
        var allFiles = StemKinds.All.Select(k => (Kind: k, Path: Path.Combine(outputFolder, StemKinds.FileName(k)))).ToList();
        string mergedTemp = Path.Combine(outputFolder, MergedTempFileName);

        // 書き込み先：ありは4つ、なしはドラム・ベース・その他（＝その他＋ボーカル）の3つ、自動は4つ＋まとめた分
        var outputs = allFiles.Take(VocalMergeSink.OutputCount(vocalMode)).Select(f => f.Path).ToList();
        if (vocalMode == StemVocalMode.Auto)
        {
            outputs.Add(mergedTemp);
        }

        using IAudioDecoder decoder = _deps.OpenDecoder(sourcePath);
        double totalFrames = decoder.TotalTime.TotalSeconds * StemModelInfo.SampleRate;
        bool createdFolder = !_deps.DirectoryExists(outputFolder);
        _deps.CreateDirectory(outputFolder);

        var streams = new List<Stream>();
        try
        {
            foreach (string output in outputs)
            {
                streams.Add(_deps.OpenWrite(output));
            }

            VocalMergeSink merger;
            using (var sink = new WavStemSink(streams, StemModelInfo.SampleRate))
            {
                merger = new VocalMergeSink(sink, vocalMode);
                var source = new SampleProviderStereoSource(decoder, StemModelInfo.SampleRate);
                Action<long>? onFrames = progress is null || totalFrames <= 0
                    ? null
                    : frames => progress(Math.Min(1.0, frames / totalFrames));
                OverlapAddSeparator.Separate(model, source, merger, onFrames, cancellationToken);
            }

            bool merged = vocalMode == StemVocalMode.Absent
                || (vocalMode == StemVocalMode.Auto && StemVocalModes.IsVocalAbsent(merger.VocalEnergy, merger.TotalEnergy));
            if (vocalMode == StemVocalMode.Auto)
            {
                FinishAuto(allFiles, mergedTemp, merged);
            }

            return new StemSeparationResult(outputFolder, merged ? allFiles.Take(3).ToList() : allFiles, merged);
        }
        catch
        {
            foreach (Stream stream in streams)
            {
                stream.Dispose();
            }

            foreach (string output in outputs)
            {
                TryRun(() => _deps.DeleteFile(output));
            }

            if (createdFolder)
            {
                TryRun(() => _deps.DeleteEmptyDirectory(outputFolder));
            }

            throw;
        }
    }

    /// <summary>
    /// 自動判定の後始末。ボーカルなしなら、その他とボーカルを消して「その他＋ボーカル」をその他にする。ありなら「その他＋ボーカル」を消す。
    /// </summary>
    private void FinishAuto(IReadOnlyList<(StemKind Kind, string Path)> allFiles, string mergedTemp, bool merged)
    {
        if (!merged)
        {
            _deps.DeleteFile(mergedTemp);
            return;
        }

        string other = allFiles[(int)StemKind.Other].Path;
        _deps.DeleteFile(allFiles[(int)StemKind.Vocals].Path);
        _deps.DeleteFile(other);
        _deps.MoveFile(mergedTemp, other);
    }

    /// <summary>
    /// フォルダにある分離済みのファイル（drums.wav など）を探す。1つも無ければ空。
    /// </summary>
    public IReadOnlyList<(StemKind Kind, string Path)> FindStemFiles(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return StemKinds.All
            .Select(k => (Kind: k, Path: Path.Combine(folder, StemKinds.FileName(k))))
            .Where(f => _deps.FileExists(f.Path))
            .ToList();
    }

    /// <summary>
    /// パートを音量をかけて混ぜ、WAV（32bit 浮動小数点）に書き出す（カラオケ用の伴奏など）。
    /// </summary>
    /// <param name="files">混ぜるファイル</param>
    /// <param name="gains">ファイルごとの音量（0 のものは読まない）</param>
    /// <param name="outputPath">書き出し先</param>
    /// <param name="cancellationToken">中止</param>
    public void ExportMix(IReadOnlyList<string> files, IReadOnlyList<float> gains, string outputPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(gains);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (files.Count != gains.Count)
        {
            throw new ArgumentException("ファイルと音量の数が違います。", nameof(gains));
        }

        var decoders = new List<(IAudioDecoder Decoder, float Gain)>();
        try
        {
            for (int i = 0; i < files.Count; i++)
            {
                if (gains[i] > 0f)
                {
                    decoders.Add((_deps.OpenDecoder(files[i]), gains[i]));
                }
            }

            if (decoders.Count == 0)
            {
                throw new InvalidOperationException("書き出すパートがありません（すべて消音になっています）。");
            }

            WaveFormat format = decoders[0].Decoder.WaveFormat;
            using Stream stream = _deps.OpenWrite(outputPath);   // WaveFileWriter はストリームを閉じないので、こちらで閉じる
            using var writer = new WaveFileWriter(stream, WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels));
            var mix = new float[format.SampleRate * format.Channels];
            var temp = new float[mix.Length];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Array.Clear(mix);
                int longest = 0;
                foreach (var (decoder, gain) in decoders)
                {
                    int read = decoder.Read(temp);
                    for (int i = 0; i < read; i++)
                    {
                        mix[i] += temp[i] * gain;
                    }

                    longest = Math.Max(longest, read);
                }

                if (longest == 0)
                {
                    break;
                }

                writer.WriteSamples(mix, 0, longest);
            }
        }
        catch
        {
            TryRun(() => _deps.DeleteFile(outputPath));
            throw;
        }
        finally
        {
            foreach (var (decoder, _) in decoders)
            {
                decoder.Dispose();
            }
        }
    }

    /// <summary>モデルを開く（2回目以降は開いたものを使う）。_modelLock を持って呼ぶ。</summary>
    private IStemModel GetModel()
    {
        try
        {
            return _model ??= _deps.OpenModel(_deps.ModelPath, StemModelInfo.StemCount);
        }
        catch (InvalidDataException ex)
        {
            throw new StemModelLoadException(ex.Message, ex);
        }
    }

    /// <summary>後片付けの失敗は無視する（元の例外を優先する）。</summary>
    private static void TryRun(Action action)
    {
        try
        {
            action();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>モデルを破棄する。分離中なら終わる（中止される）まで待つ。</summary>
    public void Dispose()
    {
        lock (_modelLock)
        {
            _model?.Dispose();
            _model = null;
        }
    }
}
