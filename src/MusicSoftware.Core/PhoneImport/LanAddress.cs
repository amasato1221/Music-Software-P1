using System.Net;
using System.Net.Sockets;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>同じネットワーク（家庭内の Wi-Fi など）のアドレスかどうかの判定。</summary>
public static class LanAddress
{
    /// <summary>
    /// 家庭内ネットワークのアドレスか（プライベートアドレス・リンクローカル・自分自身）。
    /// インターネット側のアドレスからの接続は受け付けないために使う。
    /// </summary>
    public static bool IsLocal(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        byte[] b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254);
        }

        // IPv6：fe80::/10（リンクローカル）と fc00::/7（ユニークローカル）
        return (b[0] == 0xfe && (b[1] & 0xc0) == 0x80) || (b[0] & 0xfe) == 0xfc;
    }

    /// <summary>
    /// PC のアドレスの中から、スマホが届きやすいもの（IPv4 のプライベートアドレス）を1つ選ぶ。
    /// 192.168.x.x → 10.x.x.x → 172.16〜31.x.x の順に優先する。見つからなければ null。
    /// </summary>
    public static IPAddress? PickBest(IEnumerable<IPAddress> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        return addresses
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && IsLocal(a))
            .Select(a => (Address: a, Rank: Rank(a.GetAddressBytes())))
            .Where(x => x.Rank > 0)
            .OrderBy(x => x.Rank)
            .Select(x => x.Address)
            .FirstOrDefault();
    }

    private static int Rank(byte[] b) => b[0] switch
    {
        192 => 1,
        10 => 2,
        172 => 3,
        _ => 0, // 169.254（リンクローカル）は Wi-Fi の相手に届かないことが多いので選ばない
    };
}
