using NAudio.Wave;

namespace MusicSoftware.Audio.Abstractions;

/// <summary>
/// 音を鳴らす楽器。シンセ担当が実装し、シーケンサーも使う。
/// NoteOn などは UI スレッド・MIDI スレッドから呼ばれるため、実装はスレッド安全にする。
/// </summary>
public interface ISynthesizer : ISampleProvider, IDisposable
{
    /// <summary>プリセット名の一覧</summary>
    IReadOnlyList<string> PresetNames { get; }

    /// <summary>現在のプリセット名</summary>
    string PresetName { get; }

    /// <summary>音を鳴らし始める。</summary>
    /// <param name="note">ノート番号（0～127、60=C4）</param>
    /// <param name="velocity">強さ（0～1）</param>
    void NoteOn(int note, float velocity);

    /// <summary>音を止める（リリースに入る）。</summary>
    void NoteOff(int note);

    /// <summary>すべての音を止める。</summary>
    void AllNotesOff();

    /// <summary>ピッチベンド（半音単位、±2 が標準）。</summary>
    void SetPitchBend(float semitones);

    /// <summary>コントロールチェンジ（1=モジュレーション、7=音量、10=パン、64=サステイン。値は 0～1）。</summary>
    void SetControl(int controller, float value);

    /// <summary>プリセットを読み込む。</summary>
    void LoadPreset(string presetName);
}

/// <summary>楽器を作る。シーケンサーはトラックごとに1つ作る。</summary>
public interface ISynthesizerFactory
{
    /// <summary>新しい楽器を作る。</summary>
    ISynthesizer Create(string? presetName = null);
}
