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

    /// <summary>音声ファイルを素材ブラウザと同じ形の素材にする（種類は「長い音声」）。</summary>
    public static AssetReference ToAsset(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        return new AssetReference(AssetKind.LongAudio, Path.GetFileNameWithoutExtension(filePath), filePath);
    }

    /// <summary>
    /// 「送る ▾」メニューの項目を作る。開くたびに呼んで、その時点の送り先を出す。
    /// 選んだときに <paramref name="getPath"/> のファイルを送る（ファイルがなければ選べない）。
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
                () => SendPath(action, getPath(), beforeSend),
                () => !string.IsNullOrEmpty(getPath()))))
            .ToArray();
    }

    private void SendPath(AssetLoadAction action, string? path, Action? beforeSend)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        beforeSend?.Invoke();
        Send(action, path);
    }
}
