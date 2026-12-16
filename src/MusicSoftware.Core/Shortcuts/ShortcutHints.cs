namespace MusicSoftware.Core.Shortcuts;

/// <summary>
/// 画面のツールチップやメニューに出すキーの表記を、今のキー割り当てから作る（Issue #182、詳細設計書 2.9.1）。
/// 各モードの画面は ShellViewModel を知らないので、アプリ起動時にシェルが <see cref="Default"/> へ割り当てを渡し、
/// 割り当てが変わるたびに <see cref="Update"/> で知らせる。画面側の部品（Shared.Wpf／Shared.Avalonia の ShortcutHint）は
/// <see cref="Changed"/> を受けて表示を作り直す。
/// </summary>
public sealed class ShortcutHints
{
    /// <summary>複数のコマンドのキーを並べるときの区切り</summary>
    public const string KeySeparator = "／";

    private ShortcutBindings? _bindings;

    /// <summary>アプリ全体で使う既定の表記元（起動時にシェルが割り当てを渡す）</summary>
    public static ShortcutHints Default { get; } = new();

    /// <summary>割り当てが変わった（表示を作り直す合図）</summary>
    public event EventHandler? Changed;

    /// <summary>今の割り当て（まだ渡されていなければ null）</summary>
    public ShortcutBindings? Bindings => _bindings;

    /// <summary>割り当てを入れ替えて、<see cref="Changed"/> を知らせる。</summary>
    public void Update(ShortcutBindings? bindings)
    {
        _bindings = bindings;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// コマンドの今のキーの表記（先頭のキーだけ。キーなし・不明なID・割り当て未設定は空文字）。
    /// </summary>
    public string KeyTextOf(string? commandId)
    {
        if (_bindings is null || string.IsNullOrWhiteSpace(commandId))
        {
            return string.Empty;
        }

        IReadOnlyList<KeyChord> keys = _bindings.KeysOf(commandId.Trim());
        return keys.Count == 0 ? string.Empty : keys[0].DisplayText;
    }

    /// <summary>
    /// 「,」区切りのコマンドID（"Sequencer.FullScreen,Sequencer.ClearSelection"）のキーを「／」で並べる。
    /// キーのないコマンドは飛ばし、同じ表記は1つにまとめる。どれにもキーがなければ空文字。
    /// </summary>
    public string KeysText(string? commandIds)
    {
        if (string.IsNullOrWhiteSpace(commandIds))
        {
            return string.Empty;
        }

        IEnumerable<string> texts = commandIds
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(KeyTextOf)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal);
        return string.Join(KeySeparator, texts);
    }

    /// <summary>
    /// ツールチップの文（"再生・停止（Space）"）。キーがなければ説明だけ、説明が空ならキーだけ（キーもなければ空文字）。
    /// </summary>
    /// <param name="text">説明</param>
    /// <param name="commandIds">「,」区切りのコマンドID</param>
    public string ToolTipText(string? text, string? commandIds)
    {
        string body = text ?? string.Empty;
        string keys = KeysText(commandIds);
        if (keys.Length == 0)
        {
            return body;
        }

        return body.Length == 0 ? keys : $"{body}（{keys}）";
    }
}
