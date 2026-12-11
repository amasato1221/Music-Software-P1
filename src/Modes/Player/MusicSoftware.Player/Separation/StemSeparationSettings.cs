namespace MusicSoftware.Player.Separation;

/// <summary>パート分離の設定（settings.json の player.stems 区画）。</summary>
public sealed class StemSeparationSettings
{
    /// <summary>保存先（空なら既定のミュージック\MusicSoftwareP1\パート分離）</summary>
    public string SaveFolder { get; set; } = string.Empty;

    /// <summary>ボーカルの扱い（自動判定・あり・なし）。前回選んだものを次も使う。</summary>
    public StemVocalMode VocalMode { get; set; } = StemVocalMode.Auto;

    /// <summary>分ける細かさ（4パート・6パート）。前回選んだものを次も使う。</summary>
    public StemLayout Layout { get; set; } = StemLayout.Four;

    /// <summary>トラックに変換するときに音符を揃えるグリッド（拍。0 は揃えない）</summary>
    public double TrackGridBeats { get; set; } = 0.25;

    /// <summary>トラックに変換するときにパートごとに選んだ方法（キーはパート名 Drums など、値は方法の Id）</summary>
    public Dictionary<string, string> TrackConverters { get; set; } = new();

    /// <summary>トラックに変換するとき、元のパートも音声トラックで重ねるか</summary>
    public bool TrackIncludeOriginal { get; set; }
}
