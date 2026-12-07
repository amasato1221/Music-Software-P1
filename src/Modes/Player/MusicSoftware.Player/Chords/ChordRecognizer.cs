namespace MusicSoftware.Player.Chords;

/// <summary>照合に使うコードの候補。</summary>
/// <param name="Name">表示名（"C"、"Am7" など）</param>
/// <param name="Root">根音の音名（0=C … 11=B）</param>
/// <param name="PitchClasses">構成音の音名（0～11）</param>
/// <param name="Source">共通部品のコード定義など、元の情報（移調に使う。なければ null）</param>
public sealed record ChordCandidate(string Name, int Root, IReadOnlyList<int> PitchClasses, object? Source = null);

/// <summary>
/// クロマとコードの型を照合して、一番近いコードを選ぶ（テンプレート照合）。
/// 似ている度合いはコサイン類似度（0～1）。音が小さい・どれにも近くない場合はコードなし（null）。
/// </summary>
public sealed class ChordRecognizer
{
    /// <summary>既定の「コードとみなす」似ている度合いの下限</summary>
    public const double DefaultMinScore = 0.6;

    /// <summary>既定の無音とみなす音の大きさ（実効値）</summary>
    public const double DefaultSilenceRms = 0.003;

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
            var template = new double[12];
            foreach (int pc in _candidates[c].PitchClasses)
            {
                template[((pc % 12) + 12) % 12] = 1;
            }

            // 根音を少し強くして、同じ構成音の別名（C6 と Am7 など）は根音で選ぶ
            template[((_candidates[c].Root % 12) + 12) % 12] = 1.2;
            _templates[c] = template;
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

    /// <summary>コサイン類似度（どちらかが全部 0 なら 0）。</summary>
    public static double Similarity(IReadOnlyList<float> chroma, IReadOnlyList<double> template)
    {
        double dot = 0, a = 0, b = 0;
        for (int i = 0; i < 12; i++)
        {
            dot += chroma[i] * template[i];
            a += chroma[i] * chroma[i];
            b += template[i] * template[i];
        }

        return a == 0 || b == 0 ? 0 : dot / Math.Sqrt(a * b);
    }

    /// <summary>一番近いコードの番号を返す（コードなしは -1）。</summary>
    /// <param name="chroma">12個のクロマ</param>
    /// <param name="rms">音の大きさ</param>
    public int Recognize(IReadOnlyList<float> chroma, double rms)
    {
        ArgumentNullException.ThrowIfNull(chroma);
        if (chroma.Count != 12)
        {
            throw new ArgumentException("クロマは12個にしてください。", nameof(chroma));
        }

        if (rms < SilenceRms)
        {
            return -1;
        }

        int best = -1;
        double bestScore = 0;
        for (int c = 0; c < _templates.Length; c++)
        {
            double score = Similarity(chroma, _templates[c]);
            if (score > bestScore)
            {
                best = c;
                bestScore = score;
            }
        }

        return bestScore >= MinScore ? best : -1;
    }
}
