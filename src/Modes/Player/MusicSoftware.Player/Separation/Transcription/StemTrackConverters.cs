using MusicSoftware.Core.Services;

namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>パート1つをトラックに変える依頼。</summary>
/// <param name="Stem">パート</param>
/// <param name="FilePath">分離した WAV</param>
/// <param name="Tempo">テンポ（BPM）</param>
/// <param name="GridBeats">音符を揃えるグリッドの拍数（0 は揃えない）</param>
public sealed record StemConversionRequest(StemKind Stem, string FilePath, double Tempo, double GridBeats);

/// <summary>
/// パートをトラックに変える方法1つ。種類を増やすときは、これを実装して <see cref="StemTrackConverterRegistry"/> に登録する。
/// </summary>
public interface IStemTrackConverter
{
    /// <summary>保存に使う名前（変えない）</summary>
    string Id { get; }

    /// <summary>画面に出す名前</summary>
    string DisplayName { get; }

    /// <summary>トラック名に付ける短い名前（「ベース」など）</summary>
    string ShortName { get; }

    /// <summary>できあがるトラックの種類（受け取り先が受け取れない種類は選べない）</summary>
    TrackImportKind OutputKind { get; }

    /// <summary>AI（ONNX Runtime）を使うか（使うなら Visual C++ ランタイムの確認がいる）</summary>
    bool UsesAi { get; }

    /// <summary>このパートで最初に選ぶ方法か</summary>
    bool IsDefaultFor(StemKind stem);

    /// <summary>変える（裏のスレッドで呼ばれる）。</summary>
    ImportedTrack Convert(StemConversionRequest request, IProgress<double>? progress, CancellationToken cancel);
}

/// <summary>トラックの名前の付け方。</summary>
public static class StemTrackNames
{
    /// <summary>「ベース（採譜）」のような名前</summary>
    public static string For(StemKind stem, IStemTrackConverter converter)
    {
        ArgumentNullException.ThrowIfNull(converter);
        return $"{StemKinds.DisplayName(stem)}（{converter.ShortName}）";
    }
}

/// <summary>
/// 変える方法の一覧。並びは登録した順。
/// </summary>
public sealed class StemTrackConverterRegistry
{
    private readonly List<IStemTrackConverter> _converters = new();

    /// <summary>登録されている方法</summary>
    public IReadOnlyList<IStemTrackConverter> All => _converters;

    /// <summary>登録する。同じ Id は登録できない。</summary>
    public StemTrackConverterRegistry Register(IStemTrackConverter converter)
    {
        ArgumentNullException.ThrowIfNull(converter);
        if (_converters.Any(c => c.Id == converter.Id))
        {
            throw new ArgumentException($"「{converter.Id}」はもう登録されています。", nameof(converter));
        }

        _converters.Add(converter);
        return this;
    }

    /// <summary>Id で探す（無ければ null）。</summary>
    public IStemTrackConverter? Find(string? id) => _converters.FirstOrDefault(c => c.Id == id);

    /// <summary>
    /// パートに使える方法。受け取り先が受け取れる種類だけを、そのパートの既定を先頭にして返す。
    /// 既定が複数あるときは、後から登録した方を先にする（あとで足した方法が前の既定より優先される。
    /// 受け取り先が後の方を受け取れなければ、前の既定が先頭になる）。既定でないものは登録順。
    /// </summary>
    public IReadOnlyList<IStemTrackConverter> ForStem(StemKind stem, Func<TrackImportKind, bool> canImport)
    {
        ArgumentNullException.ThrowIfNull(canImport);
        return _converters
            .Select((c, index) => (Converter: c, Index: index, IsDefault: c.IsDefaultFor(stem)))
            .Where(x => canImport(x.Converter.OutputKind))
            .OrderBy(x => x.IsDefault ? 0 : 1)
            .ThenBy(x => x.IsDefault ? -x.Index : x.Index)
            .Select(x => x.Converter)
            .ToList();
    }

    /// <summary>
    /// 最初から入っている方法を登録した一覧を作る。
    /// ドラム（MIDI）・ベース（MIDI）・鍵盤（MIDI）・メロディ（MIDI）・音声のまま。
    /// </summary>
    public static StemTrackConverterRegistry CreateDefault(TranscriptionServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var registry = new StemTrackConverterRegistry();
        registry.Register(new DrumStemConverter(services));
        foreach (PitchedProfile profile in PitchedProfile.BuiltIn)
        {
            registry.Register(new PitchedStemConverter(profile, services));
        }

        registry.Register(new AudioStemConverter());
        return registry;
    }
}

/// <summary>採譜に使う部品。テストでは偽物を渡す。</summary>
public sealed class TranscriptionServices
{
    /// <summary>WAV をモノラル・指定のサンプリング周波数で読む</summary>
    public Func<string, int, CancellationToken, float[]> ReadMono { get; init; } = StemAudioReader.ReadMono;

    /// <summary>採譜モデル（Basic Pitch）を開く（使い終わったら Dispose する）</summary>
    public required Func<INotePosteriorModel> OpenNoteModel { get; init; }
}

/// <summary>音程のあるパートの採譜の設定。</summary>
/// <param name="Id">保存に使う名前</param>
/// <param name="DisplayName">画面に出す名前</param>
/// <param name="ShortName">トラック名に付ける短い名前</param>
/// <param name="InstrumentPreset">シーケンサーの音色名の希望</param>
/// <param name="MinNote">いちばん低いノート番号</param>
/// <param name="MaxNote">いちばん高いノート番号</param>
/// <param name="Monophonic">同時に1音だけにするか</param>
/// <param name="DefaultStem">最初に選ぶパート（null はなし）</param>
public sealed record PitchedProfile(
    string Id, string DisplayName, string ShortName, string? InstrumentPreset, int MinNote, int MaxNote, bool Monophonic, StemKind? DefaultStem)
{
    /// <summary>最初から入っている設定（ベース・鍵盤・メロディ）</summary>
    public static IReadOnlyList<PitchedProfile> BuiltIn { get; } =
    [
        new("bass-notes", "ベース（MIDI・単音）", "ベース", "シンセベース", 28, 67, true, StemKind.Bass),
        new("keys-notes", "鍵盤（MIDI・和音）", "鍵盤", "プラック", 21, 108, false, StemKind.Other),
        new("melody-notes", "メロディ（MIDI・単音）", "メロディ", "リード", 40, 96, true, StemKind.Vocals),
    ];
}

/// <summary>Basic Pitch で音程のあるパートを MIDI ノートにする。</summary>
public sealed class PitchedStemConverter : IStemTrackConverter
{
    /// <summary>単音にしたときに残す最短の長さ（秒）</summary>
    public const double MinMonophonicSeconds = 0.06;

    private readonly PitchedProfile _profile;
    private readonly TranscriptionServices _services;

    /// <summary>作成する。</summary>
    public PitchedStemConverter(PitchedProfile profile, TranscriptionServices services)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _services = services ?? throw new ArgumentNullException(nameof(services));
    }

    /// <inheritdoc />
    public string Id => _profile.Id;

    /// <inheritdoc />
    public string DisplayName => _profile.DisplayName;

    /// <inheritdoc />
    public string ShortName => _profile.ShortName;

    /// <inheritdoc />
    public TrackImportKind OutputKind => TrackImportKind.Notes;

    /// <inheritdoc />
    public bool UsesAi => true;

    /// <inheritdoc />
    public bool IsDefaultFor(StemKind stem) => _profile.DefaultStem == stem;

    /// <inheritdoc />
    public ImportedTrack Convert(StemConversionRequest request, IProgress<double>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(request);
        float[] audio = _services.ReadMono(request.FilePath, BasicPitch.SampleRate, cancel);
        NotePosteriors posteriors;
        using (INotePosteriorModel model = _services.OpenNoteModel())
        {
            posteriors = NotePosteriorRunner.Run(model, audio, progress, cancel);
        }

        IReadOnlyList<TranscribedNote> notes = NoteDecoder.Decode(
            posteriors, new NoteDecoderOptions { MinNote = _profile.MinNote, MaxNote = _profile.MaxNote });
        if (_profile.Monophonic)
        {
            notes = NoteCleanup.MakeMonophonic(notes, MinMonophonicSeconds);
        }

        var imported = notes
            .Select(n =>
            {
                (double start, double length) = BeatPlacement.Place(n.StartSeconds, n.EndSeconds, request.Tempo, request.GridBeats);
                return new ImportedNote(start, length, n.Note, BeatPlacement.ToVelocity(n.Amplitude));
            })
            .ToList();
        return new NoteTrackImport(StemTrackNames.For(request.Stem, this), _profile.InstrumentPreset, false, imported);
    }
}

/// <summary>ドラムのパートをキック・スネア・ハイハットの MIDI ノートにする（AI を使わない）。</summary>
public sealed class DrumStemConverter : IStemTrackConverter
{
    /// <summary>読み込むサンプリング周波数（ハイハットの帯まで見るため）</summary>
    public const int SampleRate = 44100;

    /// <summary>ドラムの音符の長さ（拍）</summary>
    public const double HitLengthBeats = 0.25;

    /// <summary>強さの下限（弱い音も聞こえるように）</summary>
    public const double MinVelocityStrength = 0.3;

    private readonly TranscriptionServices _services;

    /// <summary>作成する。</summary>
    public DrumStemConverter(TranscriptionServices services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
    }

    /// <inheritdoc />
    public string Id => "drum-notes";

    /// <inheritdoc />
    public string DisplayName => "ドラム（MIDI・キック／スネア／ハイハット）";

    /// <inheritdoc />
    public string ShortName => "ドラム";

    /// <inheritdoc />
    public TrackImportKind OutputKind => TrackImportKind.Notes;

    /// <inheritdoc />
    public bool UsesAi => false;

    /// <inheritdoc />
    public bool IsDefaultFor(StemKind stem) => stem == StemKind.Drums;

    /// <inheritdoc />
    public ImportedTrack Convert(StemConversionRequest request, IProgress<double>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(request);
        float[] audio = _services.ReadMono(request.FilePath, SampleRate, cancel);
        IReadOnlyList<DrumHit> hits = DrumTranscriber.Transcribe(audio, SampleRate, cancel);
        progress?.Report(1);
        double grid = request.GridBeats;
        var notes = hits
            .Select(h =>
            {
                double start = Math.Max(0, BeatPlacement.ToBeats(h.Seconds, request.Tempo));
                if (grid > 0)
                {
                    start = Math.Round(start / grid) * grid;
                }

                double strength = MinVelocityStrength + (1 - MinVelocityStrength) * h.Strength;
                return new ImportedNote(start, HitLengthBeats, h.Note, BeatPlacement.ToVelocity(strength));
            })
            // 揃えた結果同じ位置に同じ音が重なったら1つにする（強い方）
            .GroupBy(n => (n.StartBeat, n.Note))
            .Select(g => g.MaxBy(n => n.Velocity)!)
            .OrderBy(n => n.StartBeat)
            .ThenBy(n => n.Note)
            .ToList();
        return new NoteTrackImport(StemTrackNames.For(request.Stem, this), null, true, notes);
    }
}

/// <summary>分離した音声をそのまま音声トラックにする（受け取り先が音声トラックに対応しているときだけ選べる）。</summary>
public sealed class AudioStemConverter : IStemTrackConverter
{
    /// <inheritdoc />
    public string Id => "audio";

    /// <inheritdoc />
    public string DisplayName => "音声のまま";

    /// <inheritdoc />
    public string ShortName => "音声";

    /// <inheritdoc />
    public TrackImportKind OutputKind => TrackImportKind.Audio;

    /// <inheritdoc />
    public bool UsesAi => false;

    /// <inheritdoc />
    /// <remarks>ボーカルは声をそのまま使うのを既定にする（メロディの採譜より後に登録するので、こちらが先頭になる）。</remarks>
    public bool IsDefaultFor(StemKind stem) => stem == StemKind.Vocals;

    /// <inheritdoc />
    public ImportedTrack Convert(StemConversionRequest request, IProgress<double>? progress, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(request);
        progress?.Report(1);
        return new AudioTrackImport(StemTrackNames.For(request.Stem, this), request.FilePath);
    }
}
