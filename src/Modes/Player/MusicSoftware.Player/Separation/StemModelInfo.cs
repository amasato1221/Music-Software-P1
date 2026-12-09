namespace MusicSoftware.Player.Separation;

/// <summary>
/// 使う AI モデル（HTDemucs 4パート版を ONNX にしたもの）の情報。
/// アプリには同梱せず、初めて使うときに取得する（本人の決定 2026-12-08）。
/// </summary>
public static class StemModelInfo
{
    /// <summary>
    /// 取得先。StemSplitio/htdemucs-onnx（Hugging Face）の重みを半分の大きさにした版。
    /// 計算は float のままなので、元の版と結果はほぼ同じ（差は 1e-4 程度）。
    /// </summary>
    public const string DownloadUrl = "https://huggingface.co/StemSplitio/htdemucs-onnx/resolve/main/htdemucs_fp16weights.onnx";

    /// <summary>保存するファイル名</summary>
    public const string FileName = "htdemucs_fp16weights.onnx";

    /// <summary>画面に出すモデルの名前</summary>
    public const string DisplayName = "HTDemucs（Meta）";

    /// <summary>モデルのサンプリング周波数</summary>
    public const int SampleRate = 44100;

    /// <summary>パート数</summary>
    public const int StemCount = 4;

    /// <summary>これより小さいファイルは取得の失敗とみなす（エラーページなどを保存しないため）</summary>
    public const long MinBytes = 10L * 1024 * 1024;

    /// <summary>取得前に出す確認（大きさ・許諾・使い方の注意）</summary>
    public const string DownloadConfirmMessage =
        "パート分離には AI モデル（" + DisplayName + "）が必要です。初回だけインターネットから取得します（百数十 MB 程度）。\n\n"
        + LicenseNoticeText
        + "分離した音も元の曲の著作権の対象です。\n\n取得しますか？";

    /// <summary>モデルの利用条件の注意（取得前の確認と「ヘルプ → 利用上の注意」で使う）</summary>
    public const string LicenseNoticeText =
        "このモデルの重みは研究目的のデータで学習されており、作者は商用利用の許諾を示していません。個人で楽しむ範囲で使ってください。";
}
