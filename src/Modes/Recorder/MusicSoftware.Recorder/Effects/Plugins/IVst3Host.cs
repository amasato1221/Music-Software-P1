namespace MusicSoftware.Recorder.Effects.Plugins;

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

    /// <summary>入力のチャンネル数（1 か 2）</summary>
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
}

/// <summary>VST3 プラグインを探す・読み込む・画面を開く（Windows の実装は画面側のプロジェクトにある）。</summary>
public interface IVst3Host
{
    /// <summary>この環境で VST3 プラグインを使えるか</summary>
    bool IsAvailable { get; }

    /// <summary>標準の VST3 フォルダにインストールされているプラグインを探す。</summary>
    IReadOnlyList<Vst3PluginInfo> Scan();

    /// <summary>
    /// 読み込む。classId が null または見つからない場合は、その .vst3 の最初のエフェクトを使う。
    /// 読み込めない場合は例外。
    /// </summary>
    IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames);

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
    public IVst3PluginInstance Load(string path, string? classId, int sampleRate, int maxBlockFrames) =>
        throw new NotSupportedException("この環境では VST3 プラグインを使えません。");

    /// <inheritdoc />
    public bool ShowEditor(IVst3PluginInstance instance, string title) =>
        throw new NotSupportedException("この環境では VST3 プラグインを使えません。");
}
