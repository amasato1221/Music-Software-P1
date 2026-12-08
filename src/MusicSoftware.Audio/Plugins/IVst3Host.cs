namespace MusicSoftware.Audio.Plugins;

/// <summary>読み込むプラグインの使い方。</summary>
public enum Vst3PluginKind
{
    /// <summary>エフェクト（音を受けて加工する）</summary>
    Effect,

    /// <summary>楽器（ノートを受けて音を出す）</summary>
    Instrument,
}

/// <summary>インストールされている VST3 プラグイン1つ（.vst3 のファイルまたはフォルダ）。</summary>
/// <param name="Path">.vst3 の場所</param>
/// <param name="Name">表示名（ファイル名から拡張子を除いたもの）</param>
public sealed record Vst3PluginInfo(string Path, string Name);

/// <summary>
/// 読み込んだ VST3 プラグイン1つ。Process は音声スレッド、それ以外は UI スレッドから呼ばれる
/// （Windows の実装は必要に応じて UI スレッドへ切り替える）。
/// </summary>
public interface IVst3PluginInstance : IDisposable
{
    /// <summary>プラグインの名前</summary>
    string Name { get; }

    /// <summary>プラグインの種類のID（同じ .vst3 に複数入っているときの区別に使う）</summary>
    string ClassId { get; }

    /// <summary>読み込んだときのサンプリング周波数</summary>
    int SampleRate { get; }

    /// <summary>1回の Process で渡せる最大のフレーム数</summary>
    int MaxBlockFrames { get; }

    /// <summary>入力のチャンネル数（エフェクトは 1 か 2、楽器は 0 のこともある）</summary>
    int InputChannels { get; }

    /// <summary>出力のチャンネル数（1 か 2）</summary>
    int OutputChannels { get; }

    /// <summary>入力が終わったあとも音が残る長さ（秒。終わらない場合は PositiveInfinity）</summary>
    double TailSeconds { get; }

    /// <summary>1ブロック処理する（インターリーブ）。</summary>
    void Process(ReadOnlySpan<float> input, Span<float> output, int frames);

    /// <summary>プラグインの設定（選んだ音色など）を保存用のバイト列にする。</summary>
    byte[] SaveState();

    /// <summary>SaveState で作ったバイト列から設定を戻す。</summary>
    void LoadState(byte[] state);

    /// <summary>
    /// 楽器にノートオンを送る（楽器として読み込んだときだけ）。音声スレッドから Process の直前に呼び、次の Process の頭で鳴る。
    /// </summary>
    /// <param name="note">ノート番号（0～127）</param>
    /// <param name="velocity">強さ（0～1）</param>
    void NoteOn(int note, float velocity);

    /// <summary>楽器にノートオフを送る（呼び方は <see cref="NoteOn"/> と同じ）。</summary>
    void NoteOff(int note);

    /// <summary>楽器にコントロールチェンジを送る（値は 0～1。呼び方は <see cref="NoteOn"/> と同じ）。</summary>
    void ControlChange(int controller, double value);

    /// <summary>楽器にピッチベンドを送る（0～1、0.5 が中央。呼び方は <see cref="NoteOn"/> と同じ）。</summary>
    void PitchBend(double normalized);
}

/// <summary>VST3 プラグインを探す・読み込む・画面を開く（Windows の実装は MusicSoftware.Shared.Wpf にあり、ModeContext で全モードに配る）。</summary>
public interface IVst3Host
{
    /// <summary>この環境で VST3 プラグインを使えるか</summary>
    bool IsAvailable { get; }

    /// <summary>標準の VST3 フォルダにインストールされているプラグインを探す。</summary>
    IReadOnlyList<Vst3PluginInfo> Scan();

    /// <summary>
    /// 読み込む。classId が null または見つからない場合は、その .vst3 の中で kind に合う最初のものを使う。
    /// 読み込めない場合（kind に合うものがない場合を含む）は例外。
    /// </summary>
    IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames, Vst3PluginKind kind = Vst3PluginKind.Effect);

    /// <summary>プラグインの画面を開く（開いていれば前に出す）。画面がないプラグインなら false。</summary>
    bool ShowEditor(IVst3PluginInstance instance, string title);
}

/// <summary>VST3 が使えない環境用（Windows 以外とテストの既定値）。</summary>
public sealed class UnsupportedVst3Host : IVst3Host
{
    /// <summary>共通のインスタンス</summary>
    public static UnsupportedVst3Host Instance { get; } = new();

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public IReadOnlyList<Vst3PluginInfo> Scan() => Array.Empty<Vst3PluginInfo>();

    /// <inheritdoc />
    public IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames, Vst3PluginKind kind = Vst3PluginKind.Effect) =>
        throw new NotSupportedException("この環境では VST3 プラグインを使えません。");

    /// <inheritdoc />
    public bool ShowEditor(IVst3PluginInstance instance, string title) =>
        throw new NotSupportedException("この環境では VST3 プラグインを使えません。");
}
