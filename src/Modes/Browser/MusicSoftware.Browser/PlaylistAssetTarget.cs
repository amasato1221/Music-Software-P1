using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Browser;

/// <summary>
/// 音声をプレイヤーのプレイリストへ追加して再生する読み込み先（プレイヤーは変更せず、既存の IPlaylistSink を使う）。
/// </summary>
public sealed class PlaylistAssetTarget : IAssetLoadTarget
{
    private readonly IPlaylistSink _sink;

    /// <summary>作成する。</summary>
    public PlaylistAssetTarget(IPlaylistSink sink)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
    }

    /// <inheritdoc />
    public string ModeId => ModeIds.Player;

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => AssetKinds.IsAudio(kind) ? "プレイヤーで再生" : null;

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (asset.FilePath is null)
        {
            return false;
        }

        _sink.Enqueue(new[] { asset.FilePath }, playNow: true);
        return true;
    }
}
