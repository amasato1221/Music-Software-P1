namespace MusicSoftware.Core.PhoneImport;

/// <summary>iPhone の「ショートカット」で「音楽ソフトへ送る」を作る手順（受け取り画面と手順書で同じ内容を使う）。</summary>
public static class ShortcutGuide
{
    /// <summary>ショートカットの名前</summary>
    public const string ShortcutName = "音楽ソフトへ送る";

    /// <summary>作り方（一度だけ行う）</summary>
    public static IReadOnlyList<string> Steps { get; } = new[]
    {
        $"iPhone の「ショートカット」アプリを開き、右上の「＋」を押す。上の名前を「{ShortcutName}」にする。",
        "下の「ⓘ」（詳細）を押し、「共有シートに表示」をオンにして「完了」を押す。",
        "上に出る「共有シートから〇〇を入力として受け取る」の〇〇を押し、「ファイル」と「メディア」だけを選ぶ。",
        "下の検索で「URLの内容を取得」を探して追加し、「URL」の所に PC の受け取り画面の「ショートカット用の URL」を貼り付ける。",
        "「URLの内容を取得」の「＞」を押し、「方法」を「POST」、「本文を要求」を「フォーム」にする。",
        "「新規フィールドを追加」→「ファイル」を選び、キーに file（半角小文字）と入れ、値には「ショートカットの入力」を選ぶ。",
        "検索で「結果を表示」を追加する（送った結果が iPhone に表示されます）。右上の「完了」で保存する。",
    };

    /// <summary>使い方（毎回）</summary>
    public static IReadOnlyList<string> Usage { get; } = new[]
    {
        "PC で「ツール → スマホから取り込み」を開く（設定で「常に受け付ける」をオンにしていれば不要）。",
        $"ボイスメモで録音を選び、「…」→「共有」→「{ShortcutName}」を押す。",
        "初回だけ「ローカルネットワーク上のデバイスの検索および接続」や「〇〇への接続を許可」が出るので「許可」を押す。",
    };

    /// <summary>届かないときの確認</summary>
    public static IReadOnlyList<string> Troubleshooting { get; } = new[]
    {
        "iPhone と PC が同じ Wi-Fi につながっているか確認する。",
        "PC の受け取り画面が「受け付け中」になっているか確認する。",
        "PC 名の URL（〇〇.local）で届かないときは、IP アドレスの URL に貼り替える（PC の IP アドレスが変わったら貼り直しが必要）。",
        "PC で初めて受け付けたとき Windows のファイアウォールの確認が出たら、「プライベート ネットワーク」で許可する。",
        "合言葉を作り直した後は、ショートカットの URL を新しいものに貼り直す。",
    };
}
