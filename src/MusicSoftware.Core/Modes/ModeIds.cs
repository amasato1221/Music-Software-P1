namespace MusicSoftware.Core.Modes;

/// <summary>モードID の定数。</summary>
public static class ModeIds
{
    /// <summary>プレイヤー</summary>
    public const string Player = "player";

    /// <summary>シンセサイザー</summary>
    public const string Synth = "synth";

    /// <summary>シーケンサー</summary>
    public const string Sequencer = "sequencer";

    /// <summary>録音・エフェクト</summary>
    public const string Recorder = "recorder";

    /// <summary>オーディオ編集（録音一覧の「編集…」の送り先、Issue #170）</summary>
    public const string AudioEdit = "audioedit";

    /// <summary>アプリ全体の設定の区画名</summary>
    public const string App = "app";
}
