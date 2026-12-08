using System.Security.Cryptography;
using System.Text;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>スマホから送るときの合言葉（URL に入れる）。</summary>
public static class PairingKey
{
    /// <summary>合言葉の長さ（16進数の文字数）</summary>
    public const int Length = 32;

    /// <summary>新しい合言葉を作る（128bit の乱数を16進数にしたもの）。</summary>
    public static string Generate() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(Length / 2));

    /// <summary>合言葉として正しい形（32文字の 0-9a-f）か。</summary>
    public static bool IsValid(string? key) =>
        key is { Length: Length } && key.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>送られてきた合言葉が正しいか（時間差で推測されないよう、一定時間で比べる）。</summary>
    /// <param name="expected">正しい合言葉</param>
    /// <param name="actual">送られてきた合言葉</param>
    public static bool Matches(string expected, string? actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (actual is null)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
    }
}
