using MusicSoftware.Core.Modes;

namespace MusicSoftware.Core.Help;

/// <summary>ようこそ画面で選べること。</summary>
public enum WelcomeChoice
{
    /// <summary>機能ツアーを見る（画面を切り替えながら主な機能を案内する）</summary>
    Tour,

    /// <summary>曲を聴く（プレイヤー）</summary>
    Listen,

    /// <summary>曲を作る（シーケンサー）</summary>
    Compose,

    /// <summary>録音する（録音・エフェクト）</summary>
    Record,

    /// <summary>曲をパートに分ける（プレイヤーのパート分離）</summary>
    SplitParts,

    /// <summary>サンプル曲を開く（シーケンサー）</summary>
    OpenSample,
}

/// <summary>ようこそ画面の選択肢1つ。</summary>
/// <param name="Choice">選択肢</param>
/// <param name="Title">ボタンの見出し</param>
/// <param name="Description">ボタンの説明</param>
/// <param name="ModeId">選んだときに開くモード（機能ツアーは null）</param>
/// <param name="Hint">開いたあとにステータスバーへ出す、次にすること（機能ツアーは null）</param>
public sealed record WelcomeItem(WelcomeChoice Choice, string Title, string Description, string? ModeId, string? Hint);

/// <summary>
/// 初回起動の「ようこそ」画面（Issue #108）の中身と、出すかどうかの判定。
/// 画面は WPF 版・Mac 版で別に作り、中身と判定はここを共通で使う。
/// </summary>
public static class WelcomeGuide
{
    /// <summary>画面の題名</summary>
    public const string Title = "ようこそ";

    /// <summary>画面の最初の説明</summary>
    public const string Lead = "Music Software P1 へようこそ。やりたいことを選ぶと、そのための画面を開きます。"
        + "この画面は「ヘルプ → ようこそ画面」、機能ツアーは「ヘルプ → 機能ツアー」からいつでも開けます。操作の説明は「ヘルプ → 使い方」で読めます。";

    /// <summary>サンプル曲を開けるモードがないときのメッセージ</summary>
    public const string SampleUnavailableMessage = "サンプル曲を開けるシーケンサーがまだ使えません（準備中）";

    /// <summary>選択肢（画面に出す順）</summary>
    public static IReadOnlyList<WelcomeItem> Items { get; } = new[]
    {
        new WelcomeItem(WelcomeChoice.Tour, "機能ツアーを見る", "画面を切り替えながら、どこで何ができるかを順に案内します（1 分ほど）。",
            null, null),
        new WelcomeItem(WelcomeChoice.Listen, "曲を聴く", "音楽ファイルを再生します。イコライザーやキー・速度の変更、コード表示も使えます。",
            ModeIds.Player, "「＋ 曲」か「＋ フォルダ」で曲を追加し、ダブルクリックで再生します"),
        new WelcomeItem(WelcomeChoice.Compose, "曲を作る", "ピアノロールに音を置いて曲を作ります。ドラムや生楽器の音、自動伴奏も使えます。",
            ModeIds.Sequencer, "「＋トラック」で楽器を足し、ピアノロールをクリックして音を置きます"),
        new WelcomeItem(WelcomeChoice.Record, "録音する", "マイクや楽器を録音します。エフェクトやギターアンプをかけられます。",
            ModeIds.Recorder, "入力デバイスを選び、「⏺ 録音」で録音を始めます"),
        new WelcomeItem(WelcomeChoice.SplitParts, "曲をパートに分ける", "曲をボーカル・ドラム・ベース・その他に分けます（初回は AI モデルを取得します）。",
            ModeIds.Player, "「パート分離」ボタンを押し、「曲を選ぶ…」で分ける曲を選びます"),
        new WelcomeItem(WelcomeChoice.OpenSample, "サンプル曲を開く", "同梱のドラムと生楽器の音で作った短い曲を、シーケンサーで開きます。",
            ModeIds.Sequencer, "サンプル曲を開きました。Space で再生・停止します"),
    };

    /// <summary>選択肢を探す。ない値なら null。</summary>
    public static WelcomeItem? Find(WelcomeChoice choice) => Items.FirstOrDefault(i => i.Choice == choice);

    /// <summary>
    /// 起動時に出すか（初めての起動では、機能ツアーのあとにようこそ画面を出す）。まだ出したことがなく、以前にアプリを使ったことがない（初めての起動）ときだけ出す。
    /// 以前から使っている人（前回のモードの記録がある）には、この機能を足した版へ更新しても出さない。
    /// </summary>
    /// <param name="welcomeShown">ようこそ画面を出したことがあるか</param>
    /// <param name="usedBefore">以前に起動したことがあるか</param>
    public static bool ShouldShowOnStartup(bool welcomeShown, bool usedBefore) => !welcomeShown && !usedBefore;
}
