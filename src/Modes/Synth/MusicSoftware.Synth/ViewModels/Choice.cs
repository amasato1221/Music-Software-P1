namespace MusicSoftware.Synth.ViewModels;

/// <summary>選択肢（コンボボックス用）。</summary>
/// <typeparam name="T">値の型</typeparam>
/// <param name="Value">値</param>
/// <param name="Label">表示名</param>
public sealed record Choice<T>(T Value, string Label);
