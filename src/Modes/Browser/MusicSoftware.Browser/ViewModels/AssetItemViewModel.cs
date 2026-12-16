using System.Globalization;
using MusicSoftware.Browser.Catalog;
using MusicSoftware.Browser.Library;
using MusicSoftware.Browser.Search;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Browser.ViewModels;

/// <summary>一覧の1行（素材1つ）。</summary>
public sealed class AssetItemViewModel : ObservableObject
{
    private AssetKind _kind;
    private IReadOnlyList<string> _tags = Array.Empty<string>();
    private bool _isFavorite;

    /// <summary>作成する。</summary>
    public AssetItemViewModel(AssetItem item, AssetLibrary library)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Refresh(library);
    }

    /// <summary>素材</summary>
    public AssetItem Item { get; }

    /// <summary>名前</summary>
    public string Name => Item.Name;

    /// <summary>場所の名前</summary>
    public string SourceName => Item.SourceName;

    /// <summary>種類（利用者が決めた種類があればそちら）</summary>
    public AssetKind Kind => _kind;

    /// <summary>種類の表示名</summary>
    public string KindText => AssetKinds.DisplayName(_kind);

    /// <summary>長さ（「分:秒.1桁」。わからなければ空）</summary>
    public string DurationText => FormatDuration(Item.Duration);

    /// <summary>テンポ（なければ空）</summary>
    public string BpmText => Item.Bpm?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>タグ（自動のタグ＋利用者のタグ）</summary>
    public IReadOnlyList<string> Tags => _tags;

    /// <summary>タグの表示</summary>
    public string TagsText => TagText.Format(_tags);

    /// <summary>お気に入り</summary>
    public bool IsFavorite => _isFavorite;

    /// <summary>お気に入りの印</summary>
    public string FavoriteMark => _isFavorite ? "★" : "";

    /// <summary>音声ファイルか</summary>
    public bool IsAudio => AssetKinds.IsAudio(Item.DetectedKind);

    /// <summary>絞り込みに使う情報</summary>
    public AssetFacts Facts => new(Name, SourceName, _kind, _tags, _isFavorite);

    /// <summary>
    /// ほかのモードの画面へドラッグで運ぶファイルの場所（音声ファイルのときだけ。プリセット・キットは null。Issue #114）
    /// </summary>
    public string? DragFilePath => IsAudio ? Item.FilePath : null;

    /// <summary>読み込み先へ渡す素材</summary>
    public AssetReference ToReference() => new(_kind, Name, Item.FilePath, Item.PreviewPreset, Bpm: Item.Bpm);

    /// <summary>保存データから種類・タグ・お気に入りを読み直す。</summary>
    public void Refresh(AssetLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);

        // 種類の手直しは音声どうしの間だけ（プリセットを音声にはしない）
        AssetKind? kindOverride = library.GetKindOverride(Item.Key);
        _kind = IsAudio && kindOverride is AssetKind k && AssetKinds.IsAudio(k) ? k : Item.DetectedKind;

        var tags = new List<string>(Item.AutoTags);
        foreach (string tag in library.GetTags(Item.Key))
        {
            if (!tags.Any(t => AssetFilter.TagEquals(t, tag)))
            {
                tags.Add(tag);
            }
        }

        _tags = tags;
        _isFavorite = library.IsFavorite(Item.Key);
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(Tags));
        OnPropertyChanged(nameof(TagsText));
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(FavoriteMark));
    }

    /// <summary>長さを表示用にする。</summary>
    public static string FormatDuration(TimeSpan? duration)
    {
        if (duration is not TimeSpan d)
        {
            return "";
        }

        int minutes = (int)d.TotalMinutes;
        // 四捨五入すると「0:60.0」になることがあるため、0.1 秒未満は切り捨てる
        double seconds = Math.Floor((d.TotalSeconds - (minutes * 60)) * 10) / 10;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes}:{seconds:00.0}");
    }
}
