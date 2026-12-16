using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Player.Models;

/// <summary>プレイリストの1曲。タグは後から読み込むため、情報は変更を通知する。</summary>
public sealed class Track : ObservableObject
{
    private TrackInfo _info;
    private bool _isCurrent;
    private bool _isSeparated;
    private bool _isMissing;

    /// <summary>作成する（情報はファイル名から仮に作る）。</summary>
    /// <param name="path">ファイルのパス</param>
    public Track(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = path;
        _info = TrackInfo.FromPath(path);
    }

    /// <summary>ファイルのパス</summary>
    public string Path { get; }

    /// <summary>曲の情報</summary>
    public TrackInfo Info
    {
        get => _info;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (SetProperty(ref _info, value))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Artist));
                OnPropertyChanged(nameof(DurationText));
            }
        }
    }

    /// <summary>タイトル</summary>
    public string Title => _info.Title;

    /// <summary>アーティスト</summary>
    public string Artist => _info.Artist;

    /// <summary>長さの表示（不明なら空）</summary>
    public string DurationText => _info.Duration > TimeSpan.Zero ? TimeFormat.Format(_info.Duration) : string.Empty;

    /// <summary>ファイルが見つからない曲か（外付けドライブを外したなど。一覧では灰色で残す）</summary>
    public bool IsMissing
    {
        get => _isMissing;
        set
        {
            if (SetProperty(ref _isMissing, value))
            {
                OnPropertyChanged(nameof(MissingText));
            }
        }
    }

    /// <summary>見つからない曲の説明（一覧のツールチップ。見つかる曲は null）</summary>
    public string? MissingText => _isMissing ? $"見つかりません：{Path}（右クリックの「場所を探す…」で選び直せます）" : null;

    /// <summary>再生中の曲か（一覧で強調表示する）</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        set => SetProperty(ref _isCurrent, value);
    }

    /// <summary>パート分離済みか（一覧に「分離済み」の印を出す）</summary>
    public bool IsSeparated
    {
        get => _isSeparated;
        set => SetProperty(ref _isSeparated, value);
    }
}
