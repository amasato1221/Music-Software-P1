using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Browser.ViewModels;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Platform;

namespace MusicSoftware.Browser;

/// <summary>
/// 素材ブラウザの入口。シェル（App の ModeCatalog）はここからモードを作る。
/// </summary>
public static class BrowserMode
{
    /// <summary>モードID（設定の区画名にも使う）</summary>
    public const string Id = "browser";

    /// <summary>タブに表示する名前</summary>
    public const string DisplayName = "素材ブラウザ";

    /// <summary>説明</summary>
    public const string Description = "ループ・ワンショット・音色・キット・エフェクトを1か所で探して試聴し、各モードへ読み込む";

    /// <summary>タブの並び順（オーディオ編集の右）</summary>
    public const int Order = 70;

    /// <summary>
    /// モードを作る。プレイヤーへの読み込み先（プレイリスト）はここで登録する。
    /// ほかのモードの読み込み先・素材は、全モードを作ったあとに ModeCatalog が <paramref name="router"/> へ登録する。
    /// </summary>
    /// <param name="context">共通サービス</param>
    /// <param name="router">読み込み先・素材の知らせ元</param>
    /// <param name="platform">OS ごとの部品（null なら WAV だけ扱う）</param>
    public static IModeModule Create(ModeContext context, AssetLoadRouter router, BrowserPlatform? platform = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(router);
        platform ??= new BrowserPlatform();
        router.Register(new PlaylistAssetTarget(context.PlaylistSink));

        var library = new AssetLibrary(new AssetLibraryStore(platform.LibraryDirectory ?? LibraryDirectory, context.Logger));
        var services = new BrowserServices
        {
            Router = router,
            Library = library,
            Builder = new AudioCatalogBuilder(platform.InfoReader ?? new WavInfoReader()),
            Previewer = new AssetPreviewer(context.AudioOutput, context.SynthesizerFactory, platform.FileOpener ?? new WavFileOpener()),
            BuiltInFolders = platform.BuiltInFolders ?? DefaultFolders(),
            Dialogs = context.Dialogs,
            Status = context.Status,
            Logger = context.Logger,
        };
        return new BrowserModeModule(context, services);
    }

    /// <summary>保存データの置き場所（%APPDATA%\MusicSoftwareP1\browser）</summary>
    public static string LibraryDirectory => Path.Combine(
        AppPaths.Current.RoamingData, "browser");

    /// <summary>
    /// アプリが決めた音声フォルダ。録音・YouTube 取り込みは既定の場所（設定で変えた場合は「フォルダを追加」で足す）。
    /// ドラムはシーケンサーの内蔵キット（アプリのフォルダの Drums）と取り込み先。
    /// 内蔵ループ（アプリのフォルダの Loops、Issue #176）は区分のフォルダごとに場所を分け、区分の名前をタグにする。
    /// </summary>
    public static IReadOnlyList<AssetFolder> DefaultFolders()
    {
        string music = AppPaths.Current.Music;
        string appData = AppPaths.Current.RoamingData;
        var folders = new List<AssetFolder>
        {
            new AssetFolder("録音", Path.Combine(music, "録音"), IsBuiltIn: true),
            new AssetFolder("YouTube取り込み", Path.Combine(music, "ダウンロード"), IsBuiltIn: true),
            new AssetFolder("内蔵ドラム", Path.Combine(AppContext.BaseDirectory, "Drums"), IsBuiltIn: true, AssetKind.OneShot, "ドラム"),
            new AssetFolder("取り込んだドラム", Path.Combine(appData, "drums"), IsBuiltIn: true, AssetKind.OneShot, "ドラム"),
        };
        foreach ((string folder, string tag) in BuiltInLoopGroups)
        {
            folders.Add(new AssetFolder($"内蔵ループ（{tag}）", Path.Combine(AppContext.BaseDirectory, "Loops", folder), IsBuiltIn: true, AssetKind.Loop, tag));
        }

        return folders;
    }

    /// <summary>内蔵ループの区分（アプリのフォルダの Loops の下のフォルダ名と、付けるタグ。tools/loops/make_loops.py と同じ）</summary>
    public static IReadOnlyList<(string Folder, string Tag)> BuiltInLoopGroups { get; } = new[]
    {
        ("drums", "ドラム"),
        ("bass", "ベース"),
        ("chords", "コード"),
        ("melody", "メロディ"),
        ("fx", "効果音"),
    };
}

/// <summary>OS ごとの部品（null の項目は既定のもの）。</summary>
public sealed class BrowserPlatform
{
    /// <summary>長さを調べる</summary>
    public IAudioInfoReader? InfoReader { get; init; }

    /// <summary>試聴用にファイルを開く</summary>
    public IAudioFileOpener? FileOpener { get; init; }

    /// <summary>アプリが決めた音声フォルダ（確認用に差し替える）</summary>
    public IReadOnlyList<AssetFolder>? BuiltInFolders { get; init; }

    /// <summary>保存データの置き場所（確認用に差し替える）</summary>
    public string? LibraryDirectory { get; init; }
}
