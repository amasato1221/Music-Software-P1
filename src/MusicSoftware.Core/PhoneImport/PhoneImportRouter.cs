using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>
/// 受け取ったファイルを、設定で選んだ取り込み先（録音・エフェクト／プレイヤー／サンプラー）へ渡す。
/// 渡す処理は UI スレッドで行う。
/// </summary>
public sealed class PhoneImportRouter
{
    private readonly Func<PhoneImportDestination> _destination;
    private readonly IUiDispatcher _dispatcher;
    private readonly IStatusReporter _status;
    private readonly IPlaylistSink _playlist;
    private readonly IReadOnlyDictionary<PhoneImportDestination, IAudioImportTarget> _targets;

    /// <summary>作成する。</summary>
    /// <param name="destination">今の取り込み先（設定）</param>
    /// <param name="dispatcher">UI スレッドへの受け渡し</param>
    /// <param name="status">ステータスバー</param>
    /// <param name="playlist">プレイヤーのプレイリスト</param>
    /// <param name="targets">録音・エフェクトとサンプラーの受け入れ口（使えないモードは含めない）</param>
    public PhoneImportRouter(
        Func<PhoneImportDestination> destination,
        IUiDispatcher dispatcher,
        IStatusReporter status,
        IPlaylistSink playlist,
        IReadOnlyDictionary<PhoneImportDestination, IAudioImportTarget> targets)
    {
        _destination = destination ?? throw new ArgumentNullException(nameof(destination));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _playlist = playlist ?? throw new ArgumentNullException(nameof(playlist));
        _targets = targets ?? throw new ArgumentNullException(nameof(targets));
    }

    /// <summary>
    /// ファイルを取り込み先へ渡す（UI スレッドへ移してから渡す）。結果の説明を返す。
    /// 取り込み先のモードが使えないときは保存だけして、その旨を返す。
    /// </summary>
    public string Deliver(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        PhoneImportDestination destination = _destination();
        string name = PhoneImportDestinationChoice.Find(destination).Name;
        string fileName = Path.GetFileName(path);
        if (destination == PhoneImportDestination.Player)
        {
            _dispatcher.Post(() =>
            {
                _playlist.Enqueue(new[] { path }, playNow: false);
                _status.Report($"スマホから「{fileName}」を受け取り、プレイリストに追加しました");
            });
            return $"{name}に入れました";
        }

        if (!_targets.TryGetValue(destination, out IAudioImportTarget? target))
        {
            return $"保存しました（{name}は今使えないため、「スマホから」フォルダに置いてあります）";
        }

        _dispatcher.Post(() =>
        {
            target.ImportAudioFiles(new[] { path });
            _status.Report($"スマホから「{fileName}」を受け取りました");
        });
        return $"{name}に入れました";
    }
}
