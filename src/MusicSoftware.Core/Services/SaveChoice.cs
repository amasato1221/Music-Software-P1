namespace MusicSoftware.Core.Services;

/// <summary>保存していない変更があるときの確認の答え（<see cref="IDialogService.AskSave"/>）。</summary>
public enum SaveChoice
{
    /// <summary>保存してから続ける</summary>
    Save,

    /// <summary>保存せずに（変更を捨てて）続ける</summary>
    DontSave,

    /// <summary>取りやめる（何もしない）</summary>
    Cancel,
}
