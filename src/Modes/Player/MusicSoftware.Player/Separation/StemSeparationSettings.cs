namespace MusicSoftware.Player.Separation;

/// <summary>パート分離の設定（settings.json の player.stems 区画）。</summary>
public sealed class StemSeparationSettings
{
    /// <summary>保存先（空なら既定のミュージック\MusicSoftwareP1\パート分離）</summary>
    public string SaveFolder { get; set; } = string.Empty;
}
