using MusicSoftware.Audio.Music;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.Harmony;

/// <summary>
/// コードトラック（<see cref="SequencerProject.ChordTrack"/>）の操作。
/// コードは位置順に並び、互いに重ならない状態を保つ。
/// </summary>
public static class ChordTrack
{
    /// <summary>コード進行の解析結果をコードトラックのコードにする（休みは入れない）。</summary>
    /// <param name="result">コード進行の解析結果</param>
    /// <param name="startTick">置き始める位置</param>
    public static IReadOnlyList<ChordRegion> FromProgression(ProgressionParseResult result, long startTick)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Items
            .Where(i => i.Chord is not null)
            .Select(i => new ChordRegion(startTick + i.StartTick, i.LengthTicks, i.Chord!.Name))
            .ToArray();
    }

    /// <summary>
    /// 既存のコードに新しいコードを上書きした結果を返す（元のリストは変えない）。
    /// 新しいコードの範囲（最初の開始～最後の終わり）にかかる既存のコードは、範囲の外の部分だけ残す。
    /// </summary>
    public static List<ChordRegion> Overwrite(IReadOnlyList<ChordRegion> existing, IReadOnlyList<ChordRegion> added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);
        var result = new List<ChordRegion>();
        if (added.Count == 0)
        {
            result.AddRange(existing.Select(r => r.Clone()));
            return result;
        }

        long from = added.Min(r => r.StartTick);
        long to = added.Max(r => r.EndTick);
        foreach (ChordRegion region in existing)
        {
            AddOutside(result, region, from, to);
        }

        result.AddRange(added.Select(r => r.Clone()));
        return Normalize(result);
    }

    /// <summary>範囲 [from, to) にかかるコードを取り除いた結果を返す（かかる部分だけ削る）。</summary>
    public static List<ChordRegion> RemoveRange(IReadOnlyList<ChordRegion> existing, long from, long to)
    {
        ArgumentNullException.ThrowIfNull(existing);
        var result = new List<ChordRegion>();
        foreach (ChordRegion region in existing)
        {
            AddOutside(result, region, from, to);
        }

        return result;
    }

    /// <summary>指定位置で鳴っているコードを返す（なければ null）。</summary>
    public static ChordRegion? At(IReadOnlyList<ChordRegion> regions, long tick)
    {
        ArgumentNullException.ThrowIfNull(regions);
        return regions.FirstOrDefault(r => r.StartTick <= tick && tick < r.EndTick);
    }

    /// <summary>コードトラック全体の範囲（コードがなければ null）。</summary>
    public static (long Start, long End)? Span(IReadOnlyList<ChordRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        return regions.Count == 0 ? null : (regions.Min(r => r.StartTick), regions.Max(r => r.EndTick));
    }

    /// <summary>
    /// 読めない・長さのないコードを除き、位置順に並べ、重なりは後のコードを優先して前のコードを短くする。
    /// コード名は表記をそろえる（例 "Cmaj7" → "CM7"）。
    /// </summary>
    public static List<ChordRegion> Normalize(IEnumerable<ChordRegion?>? regions)
    {
        var list = (regions ?? Array.Empty<ChordRegion?>())
            .Where(r => r is not null && r.StartTick >= 0 && r.LengthTicks > 0 && ChordSymbol.TryParse(r.Name, out _))
            .Select(r => new ChordRegion(r!.StartTick, r.LengthTicks, ChordSymbol.Parse(r.Name).Name))
            .OrderBy(r => r.StartTick)
            .ToList();

        var result = new List<ChordRegion>();
        foreach (ChordRegion region in list)
        {
            if (result.Count > 0)
            {
                ChordRegion last = result[^1];
                if (last.StartTick == region.StartTick)
                {
                    // 同じ位置なら後のコードに置き換える
                    result.RemoveAt(result.Count - 1);
                }
                else if (last.EndTick > region.StartTick)
                {
                    last.LengthTicks = region.StartTick - last.StartTick;
                }
            }

            result.Add(region);
        }

        return result;
    }

    /// <summary>
    /// 隣り合う同じコード（間が空いていないもの）を1つにまとめる。
    /// </summary>
    public static List<ChordRegion> MergeSame(IEnumerable<ChordRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        var result = new List<ChordRegion>();
        foreach (ChordRegion region in regions)
        {
            if (result.Count > 0 && result[^1].Name == region.Name && result[^1].EndTick == region.StartTick)
            {
                result[^1].LengthTicks += region.LengthTicks;
            }
            else
            {
                result.Add(region.Clone());
            }
        }

        return result;
    }

    /// <summary>コードの範囲 [from, to) の外にある部分を result に足す。</summary>
    private static void AddOutside(List<ChordRegion> result, ChordRegion region, long from, long to)
    {
        if (region.EndTick <= from || region.StartTick >= to)
        {
            result.Add(region.Clone());
            return;
        }

        if (region.StartTick < from)
        {
            result.Add(new ChordRegion(region.StartTick, from - region.StartTick, region.Name));
        }

        if (region.EndTick > to)
        {
            result.Add(new ChordRegion(to, region.EndTick - to, region.Name));
        }
    }
}
