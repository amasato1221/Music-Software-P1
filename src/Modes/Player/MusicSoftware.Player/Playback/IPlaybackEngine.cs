namespace MusicSoftware.Player.Playback;

/// <summary>再生エンジン（1曲分の読み込みと再生）。</summary>
public interface IPlaybackEngine : IDisposable
{
    /// <summary>最後まで再生した（音声スレッドから呼ばれる）。</summary>
    event EventHandler? PlaybackEnded;

    /// <summary>スペクトラム表示用のモノラルのサンプル（2048個ずつ。音声スレッドから呼ばれる）。</summary>
    event EventHandler<float[]>? SpectrumSamples;

    /// <summary>曲を読み込んでいるか</summary>
    bool IsLoaded { get; }

    /// <summary>再生中か（一時停止・停止中は false）</summary>
    bool IsPlaying { get; }

    /// <summary>最後まで再生し終えた状態か（読み込み・シーク・再生で解除）</summary>
    bool HasEnded { get; }

    /// <summary>再生位置</summary>
    TimeSpan Position { get; set; }

    /// <summary>曲の長さ</summary>
    TimeSpan Duration { get; }

    /// <summary>読み込んでいる曲のサンプリング周波数（読み込んでいなければ 0）</summary>
    int SampleRate { get; }

    /// <summary>音量（0～1）</summary>
    float Volume { get; set; }

    /// <summary>イコライザーを使うか</summary>
    bool EqualizerEnabled { get; set; }

    /// <summary>キー（半音、±12）。テンポは変わらない。</summary>
    int PitchSemitones { get; set; }

    /// <summary>再生速度（0.5～2.0倍）。キーは変わらない。</summary>
    double Speed { get; set; }

    /// <summary>曲を読み込む（再生はしない）。読み込めない場合は例外。</summary>
    void Load(string path);

    /// <summary>曲を閉じる。</summary>
    void Unload();

    /// <summary>再生する。</summary>
    void Play();

    /// <summary>一時停止する。</summary>
    void Pause();

    /// <summary>停止して先頭へ戻す。</summary>
    void Stop();

    /// <summary>イコライザーのバンドのゲインを設定する。</summary>
    /// <param name="band">バンド番号（0～9）</param>
    /// <param name="gainDb">ゲイン（dB、±12）</param>
    void SetEqualizerGain(int band, float gainDb);
}
