namespace MusicSoftware.Core.Modes;

/// <summary>
/// 画面の種類に依存しないキー入力。
/// </summary>
/// <param name="Key">WPF の Key 列挙の名前（"A"、"Space"、"D1"、"Tab" など）</param>
/// <param name="IsDown">押したとき true、離したとき false</param>
/// <param name="IsRepeat">押しっぱなしによる繰り返しなら true</param>
/// <param name="Ctrl">Ctrl キーが押されているか</param>
/// <param name="Shift">Shift キーが押されているか</param>
/// <param name="Alt">Alt キーが押されているか</param>
public sealed record KeyInput(string Key, bool IsDown, bool IsRepeat, bool Ctrl, bool Shift, bool Alt);
