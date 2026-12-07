using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sampler.Input;

namespace MusicSoftware.Sampler.ViewModels;

/// <summary>画面のパッド1つ分。</summary>
public sealed class PadViewModel : ObservableObject
{
    private string _name = string.Empty;
    private string _durationText = string.Empty;
    private bool _hasSample;
    private bool _isSelected;
    private bool _isActive;

    /// <summary>作成する。</summary>
    /// <param name="index">番号（0～15）</param>
    public PadViewModel(int index)
    {
        Index = index;
        KeyLabel = SamplerKeyMapper.PadKeyLabel(index);
    }

    /// <summary>番号（0～15）</summary>
    public int Index { get; }

    /// <summary>表示用の番号（1～16）</summary>
    public int Number => Index + 1;

    /// <summary>割り当てた PC キー</summary>
    public string KeyLabel { get; }

    /// <summary>音の名前（空のパッドは空文字）</summary>
    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    /// <summary>音の長さ（表示用）</summary>
    public string DurationText
    {
        get => _durationText;
        private set => SetProperty(ref _durationText, value);
    }

    /// <summary>音が入っているか</summary>
    public bool HasSample
    {
        get => _hasSample;
        private set => SetProperty(ref _hasSample, value);
    }

    /// <summary>選択中か</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>押されているか（光らせる）</summary>
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    /// <summary>表示を更新する。</summary>
    /// <param name="name">音の名前</param>
    /// <param name="duration">長さ（空のパッドは null）</param>
    public void Update(string name, TimeSpan? duration)
    {
        HasSample = duration.HasValue;
        Name = duration.HasValue ? name : string.Empty;
        DurationText = duration.HasValue ? $"{duration.Value.TotalSeconds:0.00} 秒" : string.Empty;
    }
}
