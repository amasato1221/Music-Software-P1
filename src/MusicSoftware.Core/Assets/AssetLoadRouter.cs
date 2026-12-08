using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Assets;

/// <summary>読み込み先1つ分（ボタン1つ分）。</summary>
/// <param name="Target">読み込み先のモード</param>
/// <param name="Label">ボタンに出す名前</param>
public sealed record AssetLoadAction(IAssetLoadTarget Target, string Label);

/// <summary>
/// 素材ブラウザの読み込み先と素材の知らせ元をまとめる。読み込みに成功したらそのモードへ切り替える。
/// </summary>
public sealed class AssetLoadRouter
{
    private readonly List<IAssetLoadTarget> _targets = new();
    private readonly List<IAssetProvider> _providers = new();
    private readonly IModeNavigator _navigator;

    /// <summary>作成する。</summary>
    public AssetLoadRouter(IModeNavigator navigator)
    {
        _navigator = navigator ?? throw new ArgumentNullException(nameof(navigator));
    }

    /// <summary>登録済みの読み込み先の数</summary>
    public int TargetCount => _targets.Count;

    /// <summary>読み込み先を登録する（同じものは1回だけ）。</summary>
    public void Register(IAssetLoadTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!_targets.Contains(target))
        {
            _targets.Add(target);
        }
    }

    /// <summary>素材を知らせるモード（登録順）</summary>
    public IReadOnlyList<IAssetProvider> Providers => _providers;

    /// <summary>素材を知らせるモードを登録する（同じものは1回だけ）。</summary>
    public void RegisterProvider(IAssetProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.Contains(provider))
        {
            _providers.Add(provider);
        }
    }

    /// <summary>
    /// モードを調べ、読み込み先・素材の知らせ元になっていれば登録する。どちらかに当たれば true。
    /// </summary>
    public bool RegisterModule(object module)
    {
        ArgumentNullException.ThrowIfNull(module);
        bool registered = false;
        if (module is IAssetLoadTarget target)
        {
            Register(target);
            registered = true;
        }

        if (module is IAssetProvider provider)
        {
            RegisterProvider(provider);
            registered = true;
        }

        return registered;
    }

    /// <summary>この種類を受け取れる読み込み先の一覧（登録順）。</summary>
    public IReadOnlyList<AssetLoadAction> GetActions(AssetKind kind)
    {
        var result = new List<AssetLoadAction>();
        foreach (IAssetLoadTarget target in _targets)
        {
            string? label = target.GetLoadLabel(kind);
            if (!string.IsNullOrWhiteSpace(label))
            {
                result.Add(new AssetLoadAction(target, label));
            }
        }

        return result;
    }

    /// <summary>読み込む。成功したら読み込み先のモードへ切り替えて true を返す。</summary>
    public bool Load(AssetLoadAction action, AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(asset);
        if (!action.Target.LoadAsset(asset))
        {
            return false;
        }

        _navigator.SwitchTo(action.Target.ModeId);
        return true;
    }
}
