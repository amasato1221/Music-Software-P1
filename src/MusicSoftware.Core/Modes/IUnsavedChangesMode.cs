namespace MusicSoftware.Core.Modes;

/// <summary>
/// 保存していない変更を持つことがあるモード。<see cref="IModeModule"/> と一緒に実装すると、
/// アプリの終了時にシェルが未保存のモードをまとめて確認する（<see cref="UnsavedChangesPrompt"/>）。
/// その場合、このモードの <see cref="IModeModule.CanCloseAsync"/> は終了時に呼ばれない（同じ確認を2回出さないため）。
/// </summary>
public interface IUnsavedChangesMode
{
    /// <summary>保存していない変更の名前（例「無題」「曲A」）。保存していない変更がなければ null。</summary>
    string? UnsavedName { get; }

    /// <summary>保存する（保存先を選ぶ画面が出ることがある）。保存できたら true、取りやめた・失敗したら false。</summary>
    Task<bool> SaveChangesAsync();
}
