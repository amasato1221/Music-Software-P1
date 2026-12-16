namespace MusicSoftware.Core.Services;

/// <summary>
/// ほかのモードからシーケンサーへ渡すトラックの種類。
/// 種類を増やすときは、ここに値を足し、<see cref="ImportedTrack"/> の派生を1つ作り、受け取る側で対応する。
/// </summary>
public enum TrackImportKind
{
    /// <summary>MIDI ノートのトラック（採譜した音符など）</summary>
    Notes,

    /// <summary>音声のトラック（音声ファイルをそのまま置く）</summary>
    Audio,
}

/// <summary>受け渡す音符1つ。時間は拍（4分音符=1）で、曲の頭が 0。</summary>
/// <param name="StartBeat">始まりの位置（拍）</param>
/// <param name="LengthBeats">長さ（拍。0 より大きい）</param>
/// <param name="Note">ノート番号（0～127）</param>
/// <param name="Velocity">強さ（1～127）</param>
public sealed record ImportedNote(double StartBeat, double LengthBeats, int Note, int Velocity);

/// <summary>受け渡すトラック1つ分。種類ごとに派生する。</summary>
/// <param name="Name">トラックの名前</param>
public abstract record ImportedTrack(string Name)
{
    /// <summary>トラックの種類</summary>
    public abstract TrackImportKind Kind { get; }
}

/// <summary>MIDI ノートのトラック。</summary>
/// <param name="Name">トラックの名前</param>
/// <param name="InstrumentPreset">音色名の希望（受け取る側に無ければ既定の音色になる。null は既定）</param>
/// <param name="IsDrum">ドラムのトラックか（ノート番号は GM ドラムの並び）</param>
/// <param name="Notes">音符</param>
/// <param name="Volume">トラックの音量の希望（0～1。原曲のパートの大きさの比に合わせる。null は受け取る側の既定）</param>
public sealed record NoteTrackImport(string Name, string? InstrumentPreset, bool IsDrum, IReadOnlyList<ImportedNote> Notes, double? Volume = null)
    : ImportedTrack(Name)
{
    /// <inheritdoc />
    public override TrackImportKind Kind => TrackImportKind.Notes;
}

/// <summary>音声のトラック（音声ファイルをそのまま置く）。</summary>
/// <param name="Name">トラックの名前</param>
/// <param name="FilePath">音声ファイル（WAV）の場所</param>
/// <param name="StartBeat">置く位置（拍。曲の頭が 0）</param>
/// <param name="SourceTempo">音声の元のテンポ（BPM）。分かっていれば、受け取る側は曲のテンポに合わせて鳴らす（Issue #166）。分からなければ null</param>
public sealed record AudioTrackImport(string Name, string FilePath, double StartBeat = 0, double? SourceTempo = null)
    : ImportedTrack(Name)
{
    /// <inheritdoc />
    public override TrackImportKind Kind => TrackImportKind.Audio;
}

/// <summary>まとめて渡すトラック。</summary>
/// <param name="SourceName">元になったもの（曲名など。メッセージに使う）</param>
/// <param name="Tempo">音符の拍を決めたテンポ（BPM）</param>
/// <param name="Tracks">トラック</param>
public sealed record TrackImportRequest(string SourceName, double Tempo, IReadOnlyList<ImportedTrack> Tracks);

/// <summary>受け取った結果。</summary>
/// <param name="Added">追加したトラックの数</param>
/// <param name="Skipped">追加できなかったトラックの数（上限・未対応の種類）</param>
/// <param name="Message">利用者に見せる説明</param>
public sealed record TrackImportResult(int Added, int Skipped, string Message)
{
    /// <summary>1つでも追加できたか</summary>
    public bool Succeeded => Added > 0;
}

/// <summary>
/// トラックを受け取る窓口（シーケンサー）。
/// モード（IModeModule）がこのインターフェースも実装すると、シェルが自動でつなぐ。
/// </summary>
public interface ITrackImportSink
{
    /// <summary>その種類のトラックを受け取れるか</summary>
    bool CanImport(TrackImportKind kind);

    /// <summary>トラックを追加する（1つの操作として元に戻せる）。UI スレッドから呼ぶ。</summary>
    TrackImportResult Import(TrackImportRequest request);
}

/// <summary>
/// ITrackImportSink の中継。モードが作られる前に ModeContext へ渡し、シーケンサーができたら本物をつなぐ。
/// </summary>
public sealed class TrackImportSinkProxy : ITrackImportSink
{
    /// <summary>転送先がないときのメッセージ</summary>
    public const string UnavailableMessage = "シーケンサーはまだ使えません（準備中）";

    /// <summary>本物の転送先（未設定なら null）</summary>
    public ITrackImportSink? Target { get; set; }

    /// <inheritdoc />
    public bool CanImport(TrackImportKind kind) => Target?.CanImport(kind) ?? false;

    /// <inheritdoc />
    public TrackImportResult Import(TrackImportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Target is null
            ? new TrackImportResult(0, request.Tracks.Count, UnavailableMessage)
            : Target.Import(request);
    }
}
