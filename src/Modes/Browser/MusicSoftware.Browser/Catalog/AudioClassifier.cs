using System.Text.RegularExpressions;
using MusicSoftware.Core.Assets;

namespace MusicSoftware.Browser.Catalog;

/// <summary>
/// 音声ファイルの種類（ループ／ワンショット／長い音声）とテンポを、ファイル名と長さから推定する。
/// </summary>
public static partial class AudioClassifier
{
    /// <summary>これより短ければワンショット（秒）</summary>
    public const double OneShotMaxSeconds = 2.0;

    /// <summary>これ以下ならループ、超えれば長い音声（秒）</summary>
    public const double LoopMaxSeconds = 60.0;

    /// <summary>テンポとして認める最小値</summary>
    public const int MinBpm = 40;

    /// <summary>テンポとして認める最大値</summary>
    public const int MaxBpm = 300;

    private static readonly string[] LoopWords = { "loop", "ループ" };
    private static readonly string[] OneShotWords = { "oneshot", "one-shot", "one_shot", "one shot", "ワンショット" };

    /// <summary>
    /// 種類を推定する。決め方（上から順に）：
    /// 1. 場所で決まっている種類（内蔵ドラムなど）があればそれ。
    /// 2. 名前に「loop」「ループ」があればループ。
    /// 3. 名前に「oneshot」「ワンショット」などがあればワンショット。
    /// 4. 長さがわからなければ長い音声。
    /// 5. 2秒未満ならワンショット、60秒以下ならループ、それより長ければ長い音声。
    /// </summary>
    public static AssetKind Classify(string fileName, TimeSpan? duration, AssetKind? fixedKind = null)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (fixedKind is AssetKind kind)
        {
            return kind;
        }

        if (ContainsAny(fileName, LoopWords))
        {
            return AssetKind.Loop;
        }

        if (ContainsAny(fileName, OneShotWords))
        {
            return AssetKind.OneShot;
        }

        if (duration is not TimeSpan length)
        {
            return AssetKind.LongAudio;
        }

        if (length.TotalSeconds < OneShotMaxSeconds)
        {
            return AssetKind.OneShot;
        }

        return length.TotalSeconds <= LoopMaxSeconds ? AssetKind.Loop : AssetKind.LongAudio;
    }

    /// <summary>
    /// ファイル名からテンポを読み取る（「120bpm」「120 BPM」「bpm_120」など）。40～300 の範囲外や見つからなければ null。
    /// </summary>
    public static int? ParseBpm(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        Match match = BpmPattern().Match(fileName);
        if (!match.Success)
        {
            return null;
        }

        string digits = match.Groups["a"].Success ? match.Groups["a"].Value : match.Groups["b"].Value;
        int bpm = int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
        return bpm is >= MinBpm and <= MaxBpm ? bpm : null;
    }

    private static bool ContainsAny(string text, string[] words)
    {
        foreach (string word in words)
        {
            if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"(?<!\d)(?<a>\d{2,3})\s*[-_ ]?bpm|bpm\s*[-_ ]?(?<b>\d{2,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BpmPattern();
}
