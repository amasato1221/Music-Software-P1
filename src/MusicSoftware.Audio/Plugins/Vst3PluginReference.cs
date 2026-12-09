using System.Text.Json.Serialization;

namespace MusicSoftware.Audio.Plugins;

/// <summary>
/// 保存しておく VST3 プラグインの情報（場所・種類・名前・設定）。
/// シーケンサーのインサート・トラックの楽器、シンセの楽器で使う（JSON にそのまま書く）。
/// </summary>
public sealed class Vst3PluginReference
{
    /// <summary>.vst3 の場所</summary>
    public string Path { get; set; } = "";

    /// <summary>プラグインの種類のID（不明なら null）</summary>
    public string? ClassId { get; set; }

    /// <summary>表示名</summary>
    public string Name { get; set; } = "";

    /// <summary>プラグインの設定（Base64。なければ null）</summary>
    public string? State { get; set; }

    /// <summary>使える内容か（場所が空でない）</summary>
    [JsonIgnore]
    public bool IsValid => !string.IsNullOrWhiteSpace(Path);

    /// <summary>写しを作る。</summary>
    public Vst3PluginReference Clone() => new() { Path = Path, ClassId = ClassId, Name = Name, State = State };

    /// <summary>見つかったプラグインから作る（設定なし）。</summary>
    public static Vst3PluginReference From(Vst3PluginInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return new() { Path = info.Path, Name = info.Name };
    }

    /// <summary>設定をバイト列で取り出す（なし・壊れているときは null）。</summary>
    public byte[]? GetStateBytes() => DecodeState(State);

    /// <summary>設定をバイト列で書く（null なら消す）。</summary>
    public void SetStateBytes(byte[]? state) => State = state is null ? null : Convert.ToBase64String(state);

    /// <summary>Base64 をバイト列に戻す（空・壊れているときは null）。</summary>
    public static byte[]? DecodeState(string? state)
    {
        if (string.IsNullOrEmpty(state))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(state);
        }
        catch (FormatException)
        {
            // 手で書き換えられたファイルなど。設定は初期値のまま読み込む
            return null;
        }
    }
}
