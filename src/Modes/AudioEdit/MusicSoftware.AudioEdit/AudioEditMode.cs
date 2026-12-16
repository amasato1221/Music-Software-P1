using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit.Audio;
using MusicSoftware.AudioEdit.Pages;
using MusicSoftware.AudioEdit.Timing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;

namespace MusicSoftware.AudioEdit;

/// <summary>
/// オーディオ編集モード（タイミング補正・テンポ検出と音程補正の共用タブ）の入口。
/// シェル（App の ModeCatalog）はここからモードを作る。
/// </summary>
public static class AudioEditMode
{
    /// <summary>モードID（設定の区画名にも使う）</summary>
    public const string Id = ModeIds.AudioEdit;

    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "オーディオ編集";

    /// <summary>説明</summary>
    public const string Description = "録音した音や音声ファイルのタイミング・テンポ・音程を後から直す";

    /// <summary>タブの並び順（サンプラーの右）</summary>
    public const int Order = 60;

    /// <summary>「タイミング」ページの名前</summary>
    public const string TimingTitle = "タイミング";

    /// <summary>「音程」ページの名前</summary>
    public const string PitchTitle = "音程";

    /// <summary>「切り貼り」ページの名前（Issue #170）</summary>
    public const string CutTitle = "切り貼り";

    /// <summary>ほかのモードから「切り貼り」ページで開くよう頼むときの印（<see cref="Core.Assets.AssetReference.OpenHint"/>）</summary>
    public const string CutPageHint = Core.Assets.AudioSendService.AudioEditCutHint;

    /// <summary>モードを作る。</summary>
    /// <param name="context">共通サービス</param>
    /// <param name="decoder">音声ファイルの読み込み（null なら WAV だけ）</param>
    /// <param name="pages">切替ページ（null なら標準の「タイミング」「音程」「切り貼り」）</param>
    public static IModeModule Create(ModeContext context, IAudioClipDecoder? decoder = null, IReadOnlyList<IAudioEditPage>? pages = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new AudioEditModeModule(context, decoder ?? new WavAudioClipDecoder(), pages ?? CreateDefaultPages(context.Status));
    }

    /// <summary>標準の切替ページ（各担当がここを自分のページに差し替える）。</summary>
    /// <param name="status">ステータスバー</param>
    public static IReadOnlyList<IAudioEditPage> CreateDefaultPages(IStatusReporter status) => new IAudioEditPage[]
    {
        new TimingPageViewModel(status),
        new Pitch.PitchEditPage(),
        new Cut.CutPageViewModel(status),
    };
}
