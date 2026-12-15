using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Player.Separation;

/// <summary>分離したパート1つ分の操作（ミュート・ソロ・音量）。</summary>
public sealed class StemChannelViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool _isMuted;
    private bool _isSolo;
    private double _volume = 1.0;

    /// <summary>作成する。</summary>
    /// <param name="kind">パート</param>
    /// <param name="path">ファイル</param>
    /// <param name="changed">操作が変わったときに呼ぶ処理（音量を反映する）</param>
    public StemChannelViewModel(StemKind kind, string path, Action changed)
    {
        Kind = kind;
        Path = path;
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
    }

    /// <summary>パート</summary>
    public StemKind Kind { get; }

    /// <summary>画面に出す名前</summary>
    public string Name => StemKinds.DisplayName(Kind);

    /// <summary>ファイル</summary>
    public string Path { get; }

    /// <summary>ミュート</summary>
    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                _changed();
            }
        }
    }

    /// <summary>ソロ（ソロのパートがあるときは、ソロのパートだけ鳴らす）</summary>
    public bool IsSolo
    {
        get => _isSolo;
        set
        {
            if (SetProperty(ref _isSolo, value))
            {
                _changed();
            }
        }
    }

    /// <summary>音量（0～1）</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, Math.Clamp(value, 0.0, 1.0)))
            {
                _changed();
            }
        }
    }

    /// <summary>
    /// 実際にかける音量。ミュートなら 0、ほかのパートがソロで自分がソロでなければ 0、それ以外は音量。
    /// </summary>
    /// <param name="anySolo">どれかのパートがソロか</param>
    public float EffectiveGain(bool anySolo) => IsMuted || (anySolo && !IsSolo) ? 0f : (float)Volume;
}
