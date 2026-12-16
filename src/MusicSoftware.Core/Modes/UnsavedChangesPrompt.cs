using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Modes;

/// <summary>
/// 終了時の「保存していない変更」の確認。未保存のモードが1つなら3択（保存する／保存しない／キャンセル）、
/// 2つ以上なら一覧で保存するものを選ぶ確認を1回だけ出す。
/// </summary>
public static class UnsavedChangesPrompt
{
    /// <summary>ダイアログのタイトル</summary>
    public const string Title = "保存していない変更";

    /// <summary>一覧に出す名前（例「シーケンサー：無題」）。</summary>
    public static string ItemName(IModeModule mode, string unsavedName)
    {
        ArgumentNullException.ThrowIfNull(mode);
        return $"{mode.DisplayName}：{unsavedName}";
    }

    /// <summary>1つだけのときのメッセージ。</summary>
    public static string SingleMessage(string unsavedName) =>
        $"「{unsavedName}」への変更を保存しますか？\n保存しないと変更は失われます。";

    /// <summary>複数のときのメッセージ。</summary>
    public const string ManyMessage = "保存していない変更があります。保存するものにチェックを付けてください。\nチェックを外したものの変更は失われます。";

    /// <summary>
    /// 複数の確認画面の答えを <see cref="IDialogService.AskSaveMany"/> の戻り値にする（WPF・Avalonia の画面で共通）。
    /// 保存する → チェックしたものの番号、保存しない → 空、キャンセル → null。
    /// </summary>
    /// <param name="choice">押されたボタン</param>
    /// <param name="checkedItems">チェックが付いている項目の番号</param>
    public static IReadOnlyList<int>? ToSelection(SaveChoice choice, IReadOnlyList<int> checkedItems)
    {
        ArgumentNullException.ThrowIfNull(checkedItems);
        return choice switch
        {
            SaveChoice.Save => checkedItems,
            SaveChoice.DontSave => Array.Empty<int>(),
            _ => null,
        };
    }

    /// <summary>
    /// 確認して、選ばれたものを保存する。閉じてよければ true。
    /// キャンセル、または保存を取りやめた・失敗したときは false（そのモードを <paramref name="show"/> で表に出す）。
    /// </summary>
    /// <param name="modes">すべてのモード（<see cref="IUnsavedChangesMode"/> を実装したものだけを見る）</param>
    /// <param name="dialogs">確認を出す先</param>
    /// <param name="show">モードを表に出す処理（モード ID を渡す）</param>
    public static async Task<bool> ConfirmAsync(IEnumerable<IModeModule> modes, IDialogService dialogs, Action<string> show)
    {
        ArgumentNullException.ThrowIfNull(modes);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(show);

        var unsaved = new List<(IModeModule Mode, IUnsavedChangesMode Changes, string Name)>();
        foreach (IModeModule mode in modes)
        {
            if (mode is IUnsavedChangesMode changes && changes.UnsavedName is { } name)
            {
                unsaved.Add((mode, changes, name));
            }
        }

        if (unsaved.Count == 0)
        {
            return true;
        }

        IReadOnlyList<int> toSave;
        if (unsaved.Count == 1)
        {
            // 何を保存するのか分かるよう、先にそのモードを表に出してから聞く
            (IModeModule mode, _, string name) = unsaved[0];
            show(mode.Id);
            switch (dialogs.AskSave(mode.DisplayName, SingleMessage(name)))
            {
                case SaveChoice.Save:
                    toSave = new[] { 0 };
                    break;
                case SaveChoice.DontSave:
                    return true;
                default:
                    return false;
            }
        }
        else
        {
            IReadOnlyList<int>? chosen = dialogs.AskSaveMany(Title, ManyMessage, unsaved.Select(u => ItemName(u.Mode, u.Name)).ToList());
            if (chosen is null)
            {
                return false;
            }

            toSave = chosen;
        }

        // 一覧の順に保存する。範囲外・重複の番号は無視する
        foreach (int index in toSave.Where(i => i >= 0 && i < unsaved.Count).Distinct().Order())
        {
            (IModeModule mode, IUnsavedChangesMode changes, _) = unsaved[index];
            show(mode.Id);
            if (!await changes.SaveChangesAsync().ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }
}
