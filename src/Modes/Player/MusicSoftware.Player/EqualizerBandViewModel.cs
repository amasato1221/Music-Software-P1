using MusicSoftware.Core.ViewModels;
using MusicSoftware.Player.Playback;

namespace MusicSoftware.Player;

/// <summary>イコライザーの1バンド分の表示と操作。</summary>
public sealed class EqualizerBandViewModel : ObservableObject
{
    private readonly Action<int, float> _changed;
    private float _gain;

    /// <summary>作成する。</summary>
    /// <param name="index">バンド番号</param>
    /// <param name="changed">ゲインが変わったときに呼ぶ処理（番号, dB）</param>
    public EqualizerBandViewModel(int index, Action<int, float> changed)
    {
        Index = index;
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        double frequency = EqualizerSampleProvider.Frequencies[index];
        Label = frequency >= 1000 ? $"{frequency / 1000:0}k" : $"{frequency:0}";
    }

    /// <summary>バンド番号</summary>
    public int Index { get; }

    /// <summary>周波数の表示（"31"、"1k" など）</summary>
    public string Label { get; }

    /// <summary>ゲイン（dB、±12）</summary>
    public float Gain
    {
        get => _gain;
        set
        {
            float clamped = Math.Clamp(value, -EqualizerSampleProvider.MaxGainDb, EqualizerSampleProvider.MaxGainDb);
            if (SetProperty(ref _gain, clamped))
            {
                _changed(Index, clamped);
            }
        }
    }
}
