namespace MusicSoftware.Audio.Music;

/// <summary>
/// 鳴っている音の組み合わせからコード名を判定する（プレイヤーのコード表示、シーケンサーの和音の名前など）。
/// </summary>
public static class ChordIdentifier
{
    /// <summary>
    /// ノート番号の集まりからコードを判定する。いちばん低い音をベース音とみなす。
    /// </summary>
    /// <returns>判定できなければ null（音が2種類未満、または当てはまるコードがない）</returns>
    public static ChordSymbol? Identify(IEnumerable<int> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        int[] list = notes.ToArray();
        return list.Length == 0 ? null : IdentifyPitchClasses(list, list.Min());
    }

    /// <summary>
    /// 音名（0～11。範囲外は 12 で割った余り）の集まりからコードを判定する。
    /// </summary>
    /// <param name="pitchClasses">鳴っている音名</param>
    /// <param name="bass">ベース音の音名（わからなければ null）</param>
    /// <returns>
    /// 判定できなければ null。
    /// 選び方：① 構成音がちょうど一致するもの → ② 構成音がすべて含まれ、構成音の数が最も多いもの。
    /// 同じ条件の候補が複数あれば、ルートがベース音と同じもの → コード表で先のもの → ルートが低いものの順に選ぶ。
    /// </returns>
    public static ChordSymbol? IdentifyPitchClasses(IEnumerable<int> pitchClasses, int? bass = null)
    {
        ArgumentNullException.ThrowIfNull(pitchClasses);
        int mask = pitchClasses.Aggregate(0, (m, p) => m | (1 << ChordSymbol.Mod12(p)));
        if (System.Numerics.BitOperations.PopCount((uint)mask) < 2)
        {
            return null;
        }

        int? bassPc = bass is int b ? ChordSymbol.Mod12(b) : null;
        Candidate? best = null;
        for (int t = 0; t < ChordTypes.All.Count; t++)
        {
            ChordType type = ChordTypes.All[t];
            for (int root = 0; root < 12; root++)
            {
                int chordMask = Rotate(type.PitchClassMask, root);
                if ((chordMask & mask) != chordMask)
                {
                    // 構成音が足りない
                    continue;
                }

                var candidate = new Candidate(
                    root, type, chordMask == mask, System.Numerics.BitOperations.PopCount((uint)chordMask), root == bassPc, t);
                if (best is null || candidate.IsBetterThan(best))
                {
                    best = candidate;
                }
            }
        }

        return best is null ? null : new ChordSymbol(best.Root, best.Type, bassPc);
    }

    /// <summary>ルート＝0 の音名ビットを root だけずらす。</summary>
    internal static int Rotate(int mask, int root) => ((mask << root) | (mask >> (12 - root))) & 0xFFF;

    private sealed record Candidate(int Root, ChordType Type, bool Exact, int ToneCount, bool RootIsBass, int Order)
    {
        public bool IsBetterThan(Candidate other)
        {
            if (Exact != other.Exact)
            {
                return Exact;
            }

            if (ToneCount != other.ToneCount)
            {
                return ToneCount > other.ToneCount;
            }

            if (RootIsBass != other.RootIsBass)
            {
                return RootIsBass;
            }

            // ここまで同じなら、コード表で先のもの（ルートが低いものは先に見つかるため後から来たものは選ばない）
            return Order < other.Order;
        }
    }
}
