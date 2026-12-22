using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.FileOpen;

/// <summary>ファイルを開いた結果。</summary>
/// <param name="Opened">開けたファイルの数</param>
/// <param name="Missing">見つからなかったファイルの数</param>
/// <param name="Unsupported">開ける種類ではなかったファイルの数</param>
/// <param name="ModeId">切り替えたモードID（切り替えなかったら null）</param>
public sealed record FileOpenResult(int Opened, int Missing, int Unsupported, string? ModeId);

/// <summary>
/// ダブルクリック・起動引数で渡されたファイルを、拡張子に合うモード（<see cref="IFileOpenTarget"/>）へ振り分けて開く。
/// 開けたモードのうち最初のものへ画面を切り替える。見つからない・開けない種類のファイルはステータスバーで知らせる。
/// 開くモードが指定されたとき（<see cref="LaunchRequest.ModeId"/>）は、そのモードで開ける種類のファイルをそのモードで開き、
/// 開けない種類のファイルは指定がないときと同じ振り分けにする。<see cref="IRequestedFileOpenTarget"/> は指定されたときだけ選ぶ。
/// UI スレッドから呼ぶ。
/// </summary>
public sealed class FileOpenRouter
{
    private readonly IReadOnlyList<IFileOpenTarget> _targets;
    private readonly IModeNavigator _navigator;
    private readonly IStatusReporter _status;
    private readonly Func<string, bool> _fileExists;

    /// <summary>作成する。</summary>
    /// <param name="targets">開き先（先に並んだものほど優先する）</param>
    /// <param name="navigator">モードの切り替え</param>
    /// <param name="status">ステータスバー</param>
    /// <param name="fileExists">ファイルがあるか（テストで差し替える。既定は File.Exists）</param>
    public FileOpenRouter(IEnumerable<IFileOpenTarget> targets, IModeNavigator navigator, IStatusReporter status, Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        _targets = targets.ToArray();
        _navigator = navigator ?? throw new ArgumentNullException(nameof(navigator));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _fileExists = fileExists ?? File.Exists;
    }

    /// <summary>開き先の数</summary>
    public int TargetCount => _targets.Count;

    /// <summary>ファイルを開く（モードの指定なし）。</summary>
    /// <param name="paths">開くファイル（空なら何もしない）</param>
    public FileOpenResult Open(IReadOnlyList<string> paths) => Open(paths, null);

    /// <summary>「開く」頼み（ファイルとモードの指定）のとおりに開く。</summary>
    public FileOpenResult OpenRequest(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Open(request.Files, request.ModeId);
    }

    /// <summary>ファイルを開く。</summary>
    /// <param name="paths">開くファイル（空なら何もしない）</param>
    /// <param name="modeId">開くモードの指定（null なら拡張子だけで振り分ける。知らないモードIDも指定なしと同じ）</param>
    public FileOpenResult Open(IReadOnlyList<string> paths, string? modeId)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var groups = new List<(IFileOpenTarget Target, List<string> Paths)>();
        var missing = new List<string>();
        var unsupported = new List<string>();
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !_fileExists(path))
            {
                missing.Add(path ?? string.Empty);
                continue;
            }

            IFileOpenTarget? target = FindTarget(path, modeId);
            if (target is null)
            {
                unsupported.Add(path);
                continue;
            }

            int index = groups.FindIndex(g => ReferenceEquals(g.Target, target));
            if (index < 0)
            {
                groups.Add((target, new List<string> { path }));
            }
            else
            {
                groups[index].Paths.Add(path);
            }
        }

        int opened = 0;
        string? switchedTo = null;
        foreach ((IFileOpenTarget target, List<string> group) in groups)
        {
            if (!target.OpenFiles(group))
            {
                continue;
            }

            opened += group.Count;
            if (switchedTo is null)
            {
                switchedTo = target.ModeId;
                _navigator.SwitchTo(switchedTo);
            }
        }

        if (Describe(missing, unsupported) is { } message)
        {
            _status.Report(message);
        }

        return new FileOpenResult(opened, missing.Count, unsupported.Count, switchedTo);
    }

    /// <summary>
    /// ファイルの開き先を選ぶ。指定されたモードで開ければそれを、開けなければ指定のときだけ選ぶモードを除いた先頭から探す。
    /// </summary>
    private IFileOpenTarget? FindTarget(string path, string? modeId)
    {
        if (modeId is not null
            && _targets.FirstOrDefault(t => string.Equals(t.ModeId, modeId, StringComparison.OrdinalIgnoreCase) && t.CanOpenFile(path)) is { } requested)
        {
            return requested;
        }

        return _targets.FirstOrDefault(t => t is not IRequestedFileOpenTarget && t.CanOpenFile(path));
    }

    /// <summary>開けなかったファイルの説明（なければ null）。最初の1つの名前を出し、2つ以上なら数を添える。</summary>
    internal static string? Describe(IReadOnlyList<string> missing, IReadOnlyList<string> unsupported)
    {
        if (missing.Count > 0)
        {
            return $"ファイルが見つかりません：{NameWithCount(missing)}";
        }

        if (unsupported.Count > 0)
        {
            return $"このアプリでは開けない種類のファイルです：{NameWithCount(unsupported)}";
        }

        return null;
    }

    private static string NameWithCount(IReadOnlyList<string> paths)
    {
        string name = Path.GetFileName(paths[0]);
        return paths.Count > 1 ? $"{name} ほか {paths.Count - 1} 件" : name;
    }
}

/// <summary>
/// 開くファイルの受け付け待ち。画面の準備ができる前に届いたファイル（Mac で起動と同時に届く「ファイルを開く」の知らせなど）をためておき、
/// 開く処理がつながったらまとめて渡す。つながったあとに届いたものはすぐ渡す。UI スレッドから使う。
/// </summary>
public sealed class FileOpenQueue
{
    private readonly List<string> _pending = new();
    private Action<IReadOnlyList<string>>? _open;

    /// <summary>ためているファイルの数</summary>
    public int PendingCount => _pending.Count;

    /// <summary>ファイルを受け付ける（空なら何もしない）。</summary>
    public void Enqueue(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            return;
        }

        if (_open is null)
        {
            _pending.AddRange(files);
        }
        else
        {
            _open(files);
        }
    }

    /// <summary>開く処理をつなぎ、ためていたファイルがあれば渡す。</summary>
    public void Attach(Action<IReadOnlyList<string>> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        if (_pending.Count == 0)
        {
            return;
        }

        string[] files = _pending.ToArray();
        _pending.Clear();
        open(files);
    }
}
