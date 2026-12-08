using MusicSoftware.Audio.Plugins;

namespace MusicSoftware.Sequencer.Model;

/// <summary>ミキサーの全体設定（バスとマスター）。.msproj に保存する。</summary>
public sealed class MixerSettings
{
    /// <summary>バスの数の上限</summary>
    public const int MaxBuses = 4;

    /// <summary>マスター音量（0～1、1 が 0dB）</summary>
    public float MasterVolume { get; set; } = 1f;

    /// <summary>バス（0～4本）</summary>
    public List<MixerBus> Buses { get; set; } = new();
}

/// <summary>バス1本（センドで集めた音にエフェクトをかけてマスターへ送る）。</summary>
public sealed class MixerBus
{
    /// <summary>名前</summary>
    public string Name { get; set; } = "バス";

    /// <summary>音量（0～1）</summary>
    public float Volume { get; set; } = 0.8f;

    /// <summary>パン（0=左、0.5=中央、1=右）</summary>
    public float Pan { get; set; } = 0.5f;

    /// <summary>ミュート</summary>
    public bool Mute { get; set; }

    /// <summary>インサートエフェクト（上から順にかける）</summary>
    public List<InsertSlot> Inserts { get; set; } = new();
}

/// <summary>インサートエフェクト1つ分の設定。</summary>
public sealed class InsertSlot
{
    /// <summary>1つのチャンネルに挿せる数の上限</summary>
    public const int MaxPerChannel = 4;

    /// <summary>識別子（並べ替えても同じエフェクトの残響を引き継ぐために使う）</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>エフェクトの種類のID（"reverb" など）</summary>
    public string TypeId { get; set; } = "";

    /// <summary>有効か（false なら素通し）</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>パラメーターの値（キー → 値）。ないキーはエフェクトの初期値</summary>
    public Dictionary<string, float> Parameters { get; set; } = new();

    /// <summary>VST3 エフェクト（種類が <see cref="Vst3Effect.Id"/> のとき）の場所・設定。内蔵エフェクトは null</summary>
    public Vst3PluginReference? Plugin { get; set; }

    /// <summary>複製する（識別子は新しくする）。</summary>
    public InsertSlot Clone() => new()
    {
        TypeId = TypeId,
        Enabled = Enabled,
        Parameters = new Dictionary<string, float>(Parameters),
        Plugin = Plugin?.Clone(),
    };
}

/// <summary>トラックからバスへの送り1つ。</summary>
public sealed class TrackSend
{
    /// <summary>送り先のバスの番号（0から）</summary>
    public int Bus { get; set; }

    /// <summary>送る量（0～1）</summary>
    public float Level { get; set; }

    /// <summary>フェーダーの前から送るか（true なら音量フェーダー・パンの影響を受けない）</summary>
    public bool PreFader { get; set; }
}
