using System.Windows.Input;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Assets;

/// <summary>「送る ▾」メニューの項目1つ分。</summary>
/// <param name="Label">メニューに出す名前（例：「サンプラーのパッドへ」）</param>
/// <param name="Command">選んだときの処理</param>
public sealed record AudioSendMenuItem(string Label, ICommand Command);

/// <summary>
/// 音声ファイルをほかのモード（プレイヤー・シーケンサー・サンプラー・オーディオ編集）へ送る共通の窓口。
/// 送り先は素材ブラウザと同じ <see cref="AssetLoadRouter"/> を使うので、読み込み先を足すと全部の「送る ▾」に出る。
/// App の ModeCatalog が全モードを作ったあとに <see cref="Router"/> をつなぐ。つながる前は送り先なし。
/// </summary>
public sealed class AudioSendService
{
    /// <summary>オーディオ編集へ「切り貼り」ページで開くよう頼む印（<see cref="AssetReference.OpenHint"/>、Issue #170）</summary>
    public const string AudioEditCutHint = "audioedit.cut";

    /// <summary>送り先がないときにメニューへ出す名前</summary>
    public const string NoTargetLabel = "送り先がありません";

    /// <summary>送り先の一覧（未設定なら null）</summary>
    public AssetLoadRouter? Router { get; set; }

    /// <summary>送り先の一覧につながっているか</summary>
    public bool IsConnected => Router is not null;

    /// <summary>
    /// 音声を受け取れる送り先（登録順）。<paramref name="excludeModeId"/> のモード（送る側の自分）は除く。
    /// </summary>
    public IReadOnlyList<AssetLoadAction> GetActions(string? excludeModeId)
    {
        if (Router is null)
        {
            return Array.Empty<AssetLoadAction>();
        }

        return Router.GetActions(AssetKind.LongAudio)
            .Where(a => a.Target.ModeId != excludeModeId)
            .ToArray();
    }

    /// <summary>音声ファイルを送る。送れたら送り先のモードへ切り替えて true。</summary>
    public bool Send(AssetLoadAction action, string filePath)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        return Router is not null && Router.Load(action, ToAsset(filePath));
    }

    /// <summary>
    /// 指定したモードへ音声ファイルを送る（「送る ▾」を通さないボタン用。例：録音一覧の「編集…」→ オーディオ編集）。
    /// 送れたらそのモードへ切り替えて true。送り先がない・読み込めなかったら false。
    /// </summary>
    /// <param name="modeId">送り先のモードID</param>
    /// <param name="filePath">音声ファイル</param>
    /// <param name="openHint">送り先への頼み（<see cref="AssetReference.OpenHint"/>。なければ null）</param>
    public bool SendTo(string modeId, string filePath, string? openHint = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(modeId);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        AssetLoadAction? action = FindAction(modeId);
        return action is not null && Router!.Load(action, ToAsset(filePath) with { OpenHint = openHint });
    }

    /// <summary>指定したモードが音声を受け取れるか（ボタンを押せるかの判定用）。</summary>
    public bool CanSendTo(string modeId) => FindAction(modeId) is not null;

    private AssetLoadAction? FindAction(string modeId) =>
        GetActions(excludeModeId: null).FirstOrDefault(a => a.Target.ModeId == modeId);

    /// <summary>音声ファイルを素材ブラウザと同じ形の素材にする（種類は「長い音声」）。</summary>
    public static AssetReference ToAsset(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        return new AssetReference(AssetKind.LongAudio, Path.GetFileNameWithoutExtension(filePath), filePath);
    }

    /// <summary>
    /// 「送る ▾」メニューの項目を作る。開くたびに呼んで、その時点の送り先を出す。
    /// 選んだときに、<paramref name="beforeSend"/> のあとの <paramref name="getPath"/> のファイルを送る（ファイルがなければ選べない）。
    /// 送り先がないときは、選べない「送り先がありません」を1つだけ返す。
    /// </summary>
    /// <param name="excludeModeId">送る側のモードID（メニューに出さない）</param>
    /// <param name="getPath">送るファイル（選んでいなければ null）</param>
    /// <param name="beforeSend">送る直前の処理（試聴を止めるなど。不要なら null）</param>
    public IReadOnlyList<AudioSendMenuItem> CreateMenu(string? excludeModeId, Func<string?> getPath, Action? beforeSend = null)
    {
        ArgumentNullException.ThrowIfNull(getPath);
        IReadOnlyList<AssetLoadAction> actions = GetActions(excludeModeId);
        if (actions.Count == 0)
        {
            return new[] { new AudioSendMenuItem(NoTargetLabel, new RelayCommand(() => { }, () => false)) };
        }

        return actions
            .Select(action => new AudioSendMenuItem(action.Label, new RelayCommand(
                () => SendPath(action, getPath, beforeSend),
                () => !string.IsNullOrEmpty(getPath()))))
            .ToArray();
    }

    private void SendPath(AssetLoadAction action, Func<string?> getPath, Action? beforeSend)
    {
        if (string.IsNullOrEmpty(getPath()))
        {
            return;
        }

        beforeSend?.Invoke();

        // 直前の処理で送るファイルが変わることがあるので、そのあとで取り直す
        // （シンセで録音中に送ると、録音を止めて保存したファイルを送る）
        string? path = getPath();
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        Send(action, path);
    }
}
