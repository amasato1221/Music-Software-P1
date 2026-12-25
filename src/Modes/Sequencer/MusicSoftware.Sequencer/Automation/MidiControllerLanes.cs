using System.Globalization;
using MusicSoftware.Audio.Abstractions;

namespace MusicSoftware.Sequencer.Automation;

/// <summary>
/// MIDI キーボードのペダル（サステイン CC64）・ピッチベンド・モジュレーション（CC1）を、オートメーションのレーンとして持つための決まり（Issue #165）。
/// 値はほかのレーンと同じく 0～1 で持つ。サステインは 0.5 以上で踏んでいる、ピッチベンドは 0.5 が中央（±<see cref="PitchBendRange"/> 半音）。
/// 再生では楽器（<see cref="ISynthesizer"/>）へ直接送る（ミキサーには渡さない）。
/// </summary>
public static class MidiControllerLanes
{
    /// <summary>サステインペダル（CC64）のレーンの ID</summary>
    public const string Sustain = "midi.sustain";

    /// <summary>ピッチベンドのレーンの ID</summary>
    public const string PitchBend = "midi.pitchbend";

    /// <summary>モジュレーション（CC1）のレーンの ID</summary>
    public const string Modulation = "midi.modulation";

    /// <summary>サステインペダルのコントロール番号</summary>
    public const int SustainController = 64;

    /// <summary>モジュレーションのコントロール番号</summary>
    public const int ModulationController = 1;

    /// <summary>ピッチベンドの幅（半音。MIDI キーボードからの入力と同じ ±2）</summary>
    public const float PitchBendRange = 2f;

    /// <summary>ピッチベンドの中央の値</summary>
    public const double PitchBendCenter = 0.5;

    /// <summary>サステインのレーンの情報</summary>
    public static AutomationParameterInfo SustainInfo { get; } = new(Sustain, "サステイン（ペダル）", 0, FormatSustain);

    /// <summary>ピッチベンドのレーンの情報</summary>
    public static AutomationParameterInfo PitchBendInfo { get; } = new(PitchBend, "ピッチベンド", PitchBendCenter, FormatPitchBend);

    /// <summary>モジュレーションのレーンの情報</summary>
    public static AutomationParameterInfo ModulationInfo { get; } = new(Modulation, "モジュレーション", 0, AutomationParameters.FormatPercent);

    /// <summary>3 つのレーンの情報（MIDI トラックで加えられる）</summary>
    public static IReadOnlyList<AutomationParameterInfo> All { get; } = new[] { SustainInfo, PitchBendInfo, ModulationInfo };

    /// <summary>楽器へ直接送るレーンか。</summary>
    public static bool IsMidiLane(string? id) => id is Sustain or PitchBend or Modulation;

    /// <summary>サステインのレーンの値が「踏んでいる」か。</summary>
    public static bool IsPedalDown(double value) => value >= 0.5;

    /// <summary>コントロールチェンジの値（0～127）をレーンの値にする。サステインは 64 以上で 1、それ以外は 0。</summary>
    public static double FromControl(int controller, int value) =>
        controller == SustainController ? (value >= 64 ? 1 : 0) : Math.Clamp(value, 0, 127) / 127.0;

    /// <summary>レーンの値をコントロールチェンジの値（0～127）にする。サステインは 127 か 0。</summary>
    public static int ToControl(string id, double value) =>
        id == Sustain ? (IsPedalDown(value) ? 127 : 0) : (int)Math.Round(AutomationCurve.ClampValue(value) * 127);

    /// <summary>ピッチベンドの値（-8192～8191、中央 0）をレーンの値（0～1、中央 0.5）にする。</summary>
    public static double FromPitchBend(int value14) => (Math.Clamp(value14, -8192, 8191) + 8192) / 16384.0;

    /// <summary>レーンの値をピッチベンドの値（-8192～8191）にする。</summary>
    public static int ToPitchBend(double value) => Math.Clamp((int)Math.Round(AutomationCurve.ClampValue(value) * 16384) - 8192, -8192, 8191);

    /// <summary>レーンの値をピッチベンドの半音にする。</summary>
    public static float ToSemitones(double value) => ToPitchBend(value) / 8192f * PitchBendRange;

    /// <summary>レーンの値を楽器へ送る。MIDI のレーンでなければ false。</summary>
    public static bool Apply(ISynthesizer synth, string id, double value)
    {
        ArgumentNullException.ThrowIfNull(synth);
        switch (id)
        {
            case Sustain:
                synth.SetControl(SustainController, IsPedalDown(value) ? 1f : 0f);
                return true;
            case PitchBend:
                synth.SetPitchBend(ToSemitones(value));
                return true;
            case Modulation:
                synth.SetControl(ModulationController, (float)AutomationCurve.ClampValue(value));
                return true;
            default:
                return false;
        }
    }

    /// <summary>ペダルを離し、ピッチベンドとモジュレーションを戻す（止めたとき・ループで戻ったとき）。</summary>
    public static void Reset(ISynthesizer synth)
    {
        ArgumentNullException.ThrowIfNull(synth);
        synth.SetControl(SustainController, 0f);
        synth.SetPitchBend(0f);
        synth.SetControl(ModulationController, 0f);
    }

    /// <summary>サステインの表示（「踏む」「離す」）。</summary>
    public static string FormatSustain(double value) => IsPedalDown(value) ? "踏む" : "離す";

    /// <summary>ピッチベンドの表示（半音、例 "+1.0"、"0.0"、"-2.0"）。</summary>
    public static string FormatPitchBend(double value)
    {
        float semitones = ToSemitones(value);
        string text = Math.Abs(semitones).ToString("0.0", CultureInfo.InvariantCulture);
        return semitones > 0.04f ? "+" + text : semitones < -0.04f ? "-" + text : "0.0";
    }
}
