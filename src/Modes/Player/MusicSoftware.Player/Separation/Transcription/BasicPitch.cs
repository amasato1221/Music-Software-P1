
namespace MusicSoftware.Player.Separation.Transcription;

/// <summary>
/// Spotify の Basic Pitch（Apache-2.0）の決まりごと。値は basic_pitch/constants.py・inference.py と同じ。
/// </summary>
public static class BasicPitch
{
    /// <summary>入力のサンプリング周波数</summary>
    public const int SampleRate = 22050;

    /// <summary>フレームの間隔（サンプル）</summary>
    public const int FftHop = 256;

    /// <summary>1回にモデルへ入れるサンプル数（2秒－1フレーム）</summary>
    public const int WindowSamples = SampleRate * 2 - FftHop;

    /// <summary>1回の出力のフレーム数</summary>
    public const int WindowFrames = SampleRate / FftHop * 2;

    /// <summary>前後の窓と重ねるフレーム数</summary>
    public const int OverlapFrames = 30;

    /// <summary>重ねるサンプル数</summary>
    public const int OverlapSamples = OverlapFrames * FftHop;

    /// <summary>窓を進めるサンプル数</summary>
    public const int HopSamples = WindowSamples - OverlapSamples;

    /// <summary>半音の数（ピアノの88鍵）</summary>
    public const int PitchCount = 88;

    /// <summary>いちばん低いノート番号（A0）</summary>
    public const int LowestNote = 21;

    /// <summary>1秒あたりのフレーム数（整数。Basic Pitch の ANNOTATIONS_FPS）</summary>
    public const int FramesPerSecond = SampleRate / FftHop;

    /// <summary>1フレームの秒数</summary>
    public const double FrameSeconds = (double)FftHop / SampleRate;

    /// <summary>モデルのファイル名（アプリのフォルダの Models\BasicPitch に同梱）</summary>
    public const string ModelFileName = "nmp.onnx";

    /// <summary>
    /// フレーム番号を秒にする。窓ごとのずれを直す（basic_pitch の model_frames_to_time と同じ式）。
    /// </summary>
    public static double FrameToSeconds(int frame)
    {
        double original = frame * FrameSeconds;
        int window = frame / WindowFrames;
        double windowOffset = FrameSeconds * (WindowFrames - (double)WindowSamples / FftHop) + 0.0018;
        return original - windowOffset * window;
    }
}
