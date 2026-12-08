namespace MusicSoftware.Core.PhoneImport;

/// <summary>スマホから受け取った録音を入れる先。</summary>
public enum PhoneImportDestination
{
    /// <summary>録音・エフェクトの録音一覧（既定）</summary>
    Recorder = 0,

    /// <summary>プレイヤーのプレイリスト</summary>
    Player = 1,

    /// <summary>サンプラーの選択中のパッド</summary>
    Sampler = 2,
}

/// <summary>取り込み先の選択肢（設定画面の表示用）。</summary>
/// <param name="Value">取り込み先</param>
/// <param name="Name">表示名</param>
public sealed record PhoneImportDestinationChoice(PhoneImportDestination Value, string Name)
{
    /// <summary>選択肢の一覧</summary>
    public static IReadOnlyList<PhoneImportDestinationChoice> All { get; } = new[]
    {
        new PhoneImportDestinationChoice(PhoneImportDestination.Recorder, "録音・エフェクト（録音一覧）"),
        new PhoneImportDestinationChoice(PhoneImportDestination.Player, "プレイヤー（プレイリストに追加）"),
        new PhoneImportDestinationChoice(PhoneImportDestination.Sampler, "サンプラー（選択中のパッド）"),
    };

    /// <summary>取り込み先の選択肢を探す。定義にない値は既定（録音・エフェクト）。</summary>
    public static PhoneImportDestinationChoice Find(PhoneImportDestination value) =>
        All.FirstOrDefault(c => c.Value == value) ?? All[0];

    /// <inheritdoc />
    public override string ToString() => Name;
}
