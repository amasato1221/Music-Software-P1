namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// 親（オーナー）のある小さい窓を閉じるときに、親の窓を前に出すかを決める。
/// <para>
/// Windows は、小さい窓を閉じたあとに次に前へ出す窓を毎回同じには選ばない。親が選ばれないと
/// 別のアプリが前に出て、メイン画面が裏に隠れる（「最小化された」「アプリが閉じた」ように見える）。
/// そのため、閉じる直前（まだ表示中のうち）に親を前に出す。
/// </para>
/// </summary>
public static class OwnerActivationRule
{
    /// <summary>親の窓を前に出すべきか。</summary>
    /// <param name="hasOwner">親の窓がある</param>
    /// <param name="ownerVisible">親の窓が表示されている</param>
    /// <param name="ownerMinimized">親の窓が最小化されている（本人が最小化したものは戻さない）</param>
    /// <param name="modal">確認ダイアログなど、閉じるまで他を操作できない窓（親を戻す処理は WPF が行う）</param>
    /// <param name="cancelled">閉じるのが取り消された</param>
    /// <returns>親あり かつ 親が表示中 かつ 最小化でない かつ モーダルでない かつ 取り消されていない とき true</returns>
    public static bool ShouldActivateOwner(bool hasOwner, bool ownerVisible, bool ownerMinimized, bool modal, bool cancelled)
        => hasOwner && ownerVisible && !ownerMinimized && !modal && !cancelled;
}
