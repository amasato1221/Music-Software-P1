using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Preview;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Browser.ViewModels;

/// <summary>素材ブラウザの画面が使う部品のまとめ。</summary>
public sealed class BrowserServices
{
    /// <summary>読み込み先・素材の知らせ元</summary>
    public required AssetLoadRouter Router { get; init; }

    /// <summary>タグなどの保存データ</summary>
    public required AssetLibrary Library { get; init; }

    /// <summary>音声フォルダから一覧を作る</summary>
    public required AudioCatalogBuilder Builder { get; init; }

    /// <summary>試聴</summary>
    public required AssetPreviewer Previewer { get; init; }

    /// <summary>アプリが決めた音声フォルダ（録音・YouTube 取り込み・ドラムなど）</summary>
    public required IReadOnlyList<AssetFolder> BuiltInFolders { get; init; }

    /// <summary>ダイアログ</summary>
    public required IDialogService Dialogs { get; init; }

    /// <summary>ステータスバー</summary>
    public required IStatusReporter Status { get; init; }

    /// <summary>ログ</summary>
    public required IAppLogger Logger { get; init; }

    /// <summary>時間のかかる処理を別スレッドで動かす（確認ではその場で動かすものに差し替える）</summary>
    public Func<Func<AudioCatalog>, Task<AudioCatalog>> RunInBackground { get; init; } = work => Task.Run(work);
}
