namespace MusicSoftware.Player.Chords;

/// <summary>照合に使うコードの候補。</summary>
/// <param name="Name">表示名（"C"、"Am7" など）</param>
/// <param name="Root">根音の音名（0=C … 11=B）</param>
/// <param name="PitchClasses">構成音の音名（0～11）</param>
/// <param name="Source">共通部品のコード定義など、元の情報（移調に使う。なければ null）</param>
public sealed record ChordCandidate(string Name, int Root, IReadOnlyList<int> PitchClasses, object? Source = null);

/// <summary>
/// クロマとコードの型を照合して、コードごとの「それらしさ」を求める（テンプレート照合）。
/// 型は構成音に倍音（2〜6倍）の分も少し足したもの。似ている度合いはコサイン類似度（0～1）。
/// ベース音のクロマが根音（または構成音）に合うと加点する。
/// </summary>
public sealed class ChordRecognizer
{
    /// <summary>既定の「コードとみなす」似ている度合いの下限</summary>
    public const double DefaultMinScore = 0.55;

    /// <summary>既定の無音とみなす音の大きさ（実効値）</summary>
    public const double DefaultSilenceRms = 0.003;

    /// <summary>倍音の強さの減り方（h 倍音は この値^(h-1)）</summary>
    public const double HarmonicDecay = 0.6;

    /// <summary>ベース音が根音に合うときの加点</summary>
    public const double BassRootWeight = 0.1;

    /// <summary>ベース音が根音以外の構成音に合うときの加点</summary>
    public const double BassToneWeight = 0.05;

    // h 倍音（1〜6）の音名は、元の音から 0, 0(1オクターブ上), 7(5度), 0(2オクターブ上), 4(長3度), 7(5度) 半音
    private static readonly int[] HarmonicOffsets = [0, 0, 7, 0, 4, 7];

    private readonly ChordCandidate[] _candidates;
    private readonly double[][] _templates;

    /// <summary>作成する。候補は「単純なコードほど先」に並べる（同点なら先の候補を選ぶ）。</summary>
    public ChordRecognizer(IReadOnlyList<ChordCandidate> candidates, double minScore = DefaultMinScore, double silenceRms = DefaultSilenceRms)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            throw new ArgumentException("コードの候補がありません。", nameof(candidates));
        }

        _candidates = candidates.ToArray();
        _templates = new double[_candidates.Length][];
        for (int c = 0; c < _candidates.Length; c++)
        {
            _templates[c] = BuildTemplate(_candidates[c]);
        }

        MinScore = minScore;
        SilenceRms = silenceRms;
    }

    /// <summary>候補</summary>
    public IReadOnlyList<ChordCandidate> Candidates => _candidates;

    /// <summary>コードとみなす似ている度合いの下限</summary>
    public double MinScore { get; }

    /// <summary>無音とみなす音の大きさ</summary>
    public double SilenceRms { get; }

    /// <summary>候補の型（12個。テストや確認用）</summary>
    public IReadOnlyList<double> TemplateOf(int index) => _templates[index];

    /// <summary>
    /// 型を作る。構成音（重複は1回）ごとに倍音 1〜6 を HarmonicDecay^(h-1) の重みで足し、根音は 1.2 倍にする
    /// （同じ構成音の別名 C6 と Am7 などを根音で選ぶため）。
    /// </summary>
    public static double[] BuildTemplate(ChordCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var template = new double[12];
        int root = Mod12(candidate.Root);
        foreach (int pc in candidate.PitchClasses.Select(Mod12).Distinct())
        {
            double scale = pc == root ? 1.2 : 1;
            for (int h = 0; h < HarmonicOffsets.Length; h++)
            {
                template[Mod12(pc + HarmonicOffsets[h])] += scale * Math.Pow(HarmonicDecay, h);
            }
        }

        return template;
    }

    /// <summary>コサイン類似度（どちらかが全部 0 なら 0）。</summary>
    public static double Similarity(IReadOnlyList<float> chroma, IReadOnlyList<double> template)
    {
        ArgumentNullException.ThrowIfNull(chroma);
        ArgumentNullException.ThrowIfNull(template);
        double dot = 0, a = 0, b = 0;
        for (int i = 0; i < 12; i++)
        {
            dot += chroma[i] * template[i];
            a += chroma[i] * chroma[i];
            b += template[i] * template[i];
        }

        return a == 0 || b == 0 ? 0 : dot / Math.Sqrt(a * b);
    }

    /// <summary>
    /// すべての候補のそれらしさ（類似度＋ベース音の加点）を scores に書く。
    /// ベース音の加点は、根音のベースの強さ × BassRootWeight と、根音以外の構成音で一番強いもの × BassToneWeight の大きいほう。
    /// </summary>
    /// <param name="treble">中高音域のクロマ（12個）</param>
    /// <param name="bass">ベース音のクロマ（12個、最大 1。null なら加点なし）</param>
    /// <param name="scores">結果（候補の数）</param>
    public void Score(IReadOnlyList<float> treble, IReadOnlyList<float>? bass, double[] scores)
    {
        CheckChroma(treble, nameof(treble));
        if (bass is not null)
        {
            CheckChroma(bass, nameof(bass));
        }

        ArgumentNullException.ThrowIfNull(scores);
        if (scores.Length != _candidates.Length)
        {
            throw new ArgumentException("結果の長さが候補の数と違います。", nameof(scores));
        }

        for (int c = 0; c < _candidates.Length; c++)
        {
            double score = Similarity(treble, _templates[c]);
            if (bass is not null)
            {
                int root = Mod12(_candidates[c].Root);
                double other = 0;
                foreach (int pc in _candidates[c].PitchClasses)
                {
                    if (Mod12(pc) != root)
                    {
                        other = Math.Max(other, bass[Mod12(pc)]);
                    }
                }

                score += Math.Max(bass[root] * BassRootWeight, other * BassToneWeight);
            }

            scores[c] = score;
        }
    }

    /// <summary>1フレームだけで一番近いコードの番号を返す（コードなしは -1）。</summary>
    /// <param name="chroma">12個のクロマ</param>
    /// <param name="rms">音の大きさ</param>
    /// <param name="bass">ベース音のクロマ（なければ null）</param>
    public int Recognize(IReadOnlyList<float> chroma, double rms, IReadOnlyList<float>? bass = null)
    {
        CheckChroma(chroma, nameof(chroma));
        if (rms < SilenceRms)
        {
            return -1;
        }

        var scores = new double[_candidates.Length];
        Score(chroma, bass, scores);
        int best = -1;
        double bestScore = 0;
        for (int c = 0; c < scores.Length; c++)
        {
            if (scores[c] > bestScore)
            {
                best = c;
                bestScore = scores[c];
            }
        }

        return bestScore >= MinScore ? best : -1;
    }

    private static void CheckChroma(IReadOnlyList<float> chroma, string name)
    {
        ArgumentNullException.ThrowIfNull(chroma, name);
        if (chroma.Count != 12)
        {
            throw new ArgumentException("クロマは12個にしてください。", name);
        }
    }

    private static int Mod12(int value) => ((value % 12) + 12) % 12;
}
