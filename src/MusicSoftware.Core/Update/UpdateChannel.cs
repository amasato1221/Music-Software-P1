namespace MusicSoftware.Core.Update;

/// <summary>更新を受け取る系統。</summary>
public enum UpdateChannel
{
    /// <summary>安定版（既定）。release ブランチから公開した版だけを受け取る</summary>
    Stable = 0,

    /// <summary>開発者版。main から公開したプレビュー版（例 0.11.0-beta.1）と安定版の両方を受け取る</summary>
    Developer = 1,
}

/// <summary>更新を探しに行く先（Velopack のチャネルと、GitHub のプレリリースを含めるか）。</summary>
/// <param name="VelopackChannel">Velopack のチャネル名（vpk pack --channel と同じ）</param>
/// <param name="IncludePrerelease">GitHub のプレリリースも探すか</param>
public sealed record UpdateFeed(string VelopackChannel, bool IncludePrerelease);

/// <summary>更新の系統の決まり。</summary>
public static class UpdateChannelPolicy
{
    /// <summary>安定版の Velopack チャネル名（Windows の既定のチャネル。これまでの版もすべてこのチャネル）</summary>
    public const string StableChannelName = "win";

    /// <summary>開発者版の Velopack チャネル名</summary>
    public const string DeveloperChannelName = "dev";

    /// <summary>
    /// 系統から更新の探し先を決める。定義にない値は安定版として扱う
    /// （設定ファイルを手で書き換えた場合などに、開発者版が届かないようにするため）。
    /// </summary>
    public static UpdateFeed GetFeed(UpdateChannel channel) => channel == UpdateChannel.Developer
        ? new UpdateFeed(DeveloperChannelName, IncludePrerelease: true)
        : new UpdateFeed(StableChannelName, IncludePrerelease: false);

    /// <summary>
    /// 版数が開発者版（プレビュー）かどうか。「数字.数字.数字-何か」の形なら開発者版。
    /// ビルド情報（+の後ろ）は無視する。null や空なら false。
    /// </summary>
    public static bool IsPreviewVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        int plus = version.IndexOf('+', StringComparison.Ordinal);
        string core = plus >= 0 ? version[..plus] : version;
        return core.Contains('-', StringComparison.Ordinal);
    }
}

/// <summary>更新の系統の選択肢（設定画面の表示用）。</summary>
/// <param name="Value">系統</param>
/// <param name="Name">表示名</param>
public sealed record UpdateChannelChoice(UpdateChannel Value, string Name)
{
    /// <summary>選択肢の一覧</summary>
    public static IReadOnlyList<UpdateChannelChoice> All { get; } = new[]
    {
        new UpdateChannelChoice(UpdateChannel.Stable, "安定版（おすすめ）"),
        new UpdateChannelChoice(UpdateChannel.Developer, "開発者版（新しい機能を先に試す。不具合が残っていることがあります）"),
    };

    /// <summary>系統の選択肢を探す。定義にない値は既定（安定版）。</summary>
    public static UpdateChannelChoice Find(UpdateChannel value) =>
        All.FirstOrDefault(c => c.Value == value) ?? All[0];

    /// <inheritdoc />
    public override string ToString() => Name;
}
