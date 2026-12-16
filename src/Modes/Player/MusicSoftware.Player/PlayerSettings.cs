using MusicSoftware.Player.Models;
using MusicSoftware.Player.Playback;

namespace MusicSoftware.Player;

/// <summary>プレイヤーの設定（区画 "player"）。終了時に保存し、次回起動時に元へ戻す。</summary>
public sealed class PlayerSettings
{
    /// <summary>音量（0～1）</summary>
    public double Volume { get; set; } = 0.8;

    /// <summary>ミュート</summary>
    public bool Muted { get; set; }

    /// <summary>シャッフル</summary>
    public bool Shuffle { get; set; }

    /// <summary>リピート</summary>
    public RepeatMode Repeat { get; set; }

    /// <summary>イコライザーを使うか</summary>
    public bool EqualizerEnabled { get; set; } = true;

    /// <summary>イコライザーのプリセット名</summary>
    public string EqualizerPreset { get; set; } = EqualizerPresets.Flat;

    /// <summary>イコライザーの各バンドのゲイン（dB）</summary>
    public float[] EqualizerGains { get; set; } = new float[EqualizerSampleProvider.BandCount];

    /// <summary>キー（半音、±12）</summary>
    public int PitchSemitones { get; set; }

    /// <summary>再生速度（0.5～2.0倍）</summary>
    public double Speed { get; set; } = 1.0;

    /// <summary>コードを表示するか</summary>
    public bool ShowChords { get; set; } = true;

    /// <summary>キーと速度を曲ごとに覚えるか（オフならアプリ全体で1つ）</summary>
    public bool RememberPitchSpeedPerSong { get; set; }

    /// <summary>長い曲（10分以上）は前回の続きから再生するか</summary>
    public bool ResumeLongTracks { get; set; } = true;

    /// <summary>A-B をくり返すたびに少しずつ速くするか</summary>
    public bool SpeedRampEnabled { get; set; }

    /// <summary>くり返すたびに上げる割合（%）</summary>
    public int SpeedRampStepPercent { get; set; } = 5;

    /// <summary>速くするときの上限（倍）</summary>
    public double SpeedRampTarget { get; set; } = 1.0;

    /// <summary>プレイリストの曲（ファイルのパス）</summary>
    public List<string> Playlist { get; set; } = new();
}
