using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.AudioTracks;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>「ファイルの探し直し」画面（D-12）の1行：見つからない音声ファイル1つ。</summary>
public sealed class MissingClipItem : ObservableObject
{
    private string? _newPath;

    /// <summary>作成する。</summary>
    /// <param name="originalPath">保存されていた場所</param>
    /// <param name="clipCount">このファイルを使うクリップの数</param>
    /// <param name="locate">「場所を指定…」を押したときの処理</param>
    public MissingClipItem(string originalPath, int clipCount, Action<MissingClipItem> locate)
    {
        ArgumentNullException.ThrowIfNull(originalPath);
        ArgumentNullException.ThrowIfNull(locate);
        OriginalPath = originalPath;
        FileName = ClipFileLocator.FileNameOf(originalPath);
        ClipCount = clipCount;
        LocateCommand = new RelayCommand(() => locate(this));
    }

    /// <summary>保存されていた場所</summary>
    public string OriginalPath { get; }

    /// <summary>ファイル名</summary>
    public string FileName { get; }

    /// <summary>このファイルを使うクリップの数</summary>
    public int ClipCount { get; }

    /// <summary>指定し直した場所（まだなら null）</summary>
    public string? NewPath
    {
        get => _newPath;
        set
        {
            if (SetProperty(ref _newPath, value))
            {
                OnPropertyChanged(nameof(IsFound));
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    /// <summary>場所が決まったか</summary>
    public bool IsFound => _newPath is not null;

    /// <summary>状態の表示</summary>
    public string StatusText => _newPath is null ? $"見つかりません（クリップ {ClipCount} 個）" : $"→ {_newPath}";

    /// <summary>「場所を指定…」</summary>
    public RelayCommand LocateCommand { get; }
}

/// <summary>
/// 「ファイルの探し直し」画面（D-12、Issue #109）の状態。曲を開いたときに見つからなかった音声ファイルを一覧にし、
/// 1つずつ場所を指定し直す。1つ指定すると、同じフォルダにある他の見つからないファイルも自動で決める。
/// 「反映」でクリップの場所を書き換える（<see cref="Apply"/>）。キャンセルなら何も変えない。
/// </summary>
public sealed class ClipRelinkViewModel : ObservableObject
{
    private readonly SequencerProject _project;
    private readonly Func<MissingClipItem, string?> _chooseFile;
    private readonly Func<string, bool> _exists;

    /// <summary>作成する。</summary>
    /// <param name="project">曲</param>
    /// <param name="missing">見つからないファイルの場所（<see cref="ClipLocateResult.Missing"/>）</param>
    /// <param name="chooseFile">ファイルを選ばせる処理（キャンセルなら null）</param>
    /// <param name="exists">ファイルがあるか（null なら <see cref="File.Exists(string)"/>）</param>
    public ClipRelinkViewModel(SequencerProject project, IEnumerable<string> missing, Func<MissingClipItem, string?> chooseFile, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(missing);
        ArgumentNullException.ThrowIfNull(chooseFile);
        _project = project;
        _chooseFile = chooseFile;
        _exists = exists ?? File.Exists;
        var clips = ClipFileLocator.AudioClipsOf(project).ToList();
        Items = missing
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => new MissingClipItem(p, clips.Count(c => string.Equals(c.FilePath, p, StringComparison.OrdinalIgnoreCase)), Locate))
            .ToList();
    }

    /// <summary>見つからないファイルの一覧</summary>
    public IReadOnlyList<MissingClipItem> Items { get; }

    /// <summary>場所が決まったファイルの数</summary>
    public int FoundCount => Items.Count(i => i.IsFound);

    /// <summary>反映できるものがあるか</summary>
    public bool CanApply => FoundCount > 0;

    /// <summary>上部の説明</summary>
    public string Summary => $"{Items.Count} 個の音声ファイルが見つかりません。場所を指定すると、同じフォルダにある他のファイルも自動で探します（指定済み {FoundCount} 個）。";

    /// <summary>1つの場所を指定させ、同じフォルダの他のファイルも探す。</summary>
    public void Locate(MissingClipItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        string? path = _chooseFile(item);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        item.NewPath = path;
        string? folder = Path.GetDirectoryName(path);
        if (folder is not null)
        {
            foreach (MissingClipItem other in Items.Where(i => !i.IsFound && i.FileName.Length > 0))
            {
                string candidate = Path.Combine(folder, other.FileName);
                if (_exists(candidate))
                {
                    other.NewPath = candidate;
                }
            }
        }

        OnPropertyChanged(nameof(FoundCount));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>指定した場所をクリップへ反映する（履歴には残さない）。</summary>
    /// <returns>場所を書き換えたクリップの数</returns>
    public int Apply()
    {
        int changed = 0;
        foreach (AudioClipRegion clip in ClipFileLocator.AudioClipsOf(_project))
        {
            MissingClipItem? item = Items.FirstOrDefault(i => i.IsFound && string.Equals(i.OriginalPath, clip.FilePath, StringComparison.OrdinalIgnoreCase));
            if (item is not null)
            {
                clip.FilePath = item.NewPath!;
                changed++;
            }
        }

        return changed;
    }
}
