using MusicSoftware.Core.Modes;

namespace MusicSoftware.Synth.Input;

/// <summary>PC キーボードの操作の結果</summary>
public enum KeyActionType
{
    /// <summary>シンセでは使わないキー（シェルへ回す）</summary>
    NotHandled,

    /// <summary>シンセのキーだが何もしない（キーリピートなど）</summary>
    Consumed,

    /// <summary>音を鳴らす</summary>
    NoteOn,

    /// <summary>音を止める</summary>
    NoteOff,

    /// <summary>オクターブが変わった</summary>
    OctaveChanged,
}

/// <summary>PC キーボードの操作の結果。</summary>
/// <param name="Type">種類</param>
/// <param name="Note">ノート番号（NoteOn・NoteOff のとき）</param>
public readonly record struct KeyAction(KeyActionType Type, int Note = -1);

/// <summary>
/// PC キーボードを鍵盤として使うための割り当て（詳細設計 5.3）。
/// オクターブ 4 のとき A=C4 … P=D#5。Z/X でオクターブ −/+。キーリピートは無視する。
/// 押したときのノートを覚えておき、オクターブを変えた後に離しても正しい音を止める。
/// </summary>
public sealed class PcKeyboardMapper
{
    /// <summary>オクターブの最小値</summary>
    public const int MinOctave = 1;

    /// <summary>オクターブの最大値</summary>
    public const int MaxOctave = 7;

    /// <summary>オクターブの既定値</summary>
    public const int DefaultOctave = 4;

    private static readonly Dictionary<string, int> Offsets = new(StringComparer.Ordinal)
    {
        ["A"] = 0, ["W"] = 1, ["S"] = 2, ["E"] = 3, ["D"] = 4, ["F"] = 5, ["T"] = 6, ["G"] = 7,
        ["Y"] = 8, ["H"] = 9, ["U"] = 10, ["J"] = 11, ["K"] = 12, ["O"] = 13, ["L"] = 14, ["P"] = 15,
    };

    private readonly Dictionary<string, int> _down = new(StringComparer.Ordinal);
    private int _octave = DefaultOctave;

    /// <summary>オクターブ（1～7。範囲外は丸める）</summary>
    public int Octave
    {
        get => _octave;
        set => _octave = Math.Clamp(value, MinOctave, MaxOctave);
    }

    /// <summary>押されているキーの数</summary>
    public int PressedCount => _down.Count;

    /// <summary>キーがシンセ用（音を鳴らすキー、または Z/X）かどうか。</summary>
    public static bool IsSynthKey(string key) => Offsets.ContainsKey(key) || key == "Z" || key == "X";

    /// <summary>オクターブとキーからノート番号を求める（オクターブ 4・A のとき 60）。</summary>
    public static int NoteOf(int octave, int offset) => (octave + 1) * 12 + offset;

    /// <summary>キー入力を解釈する。</summary>
    public KeyAction Handle(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);

        // Ctrl・Alt 付きはシェルのショートカット用に残す
        if (key.Ctrl || key.Alt || !IsSynthKey(key.Key))
        {
            return new KeyAction(KeyActionType.NotHandled);
        }

        if (key.Key == "Z" || key.Key == "X")
        {
            return HandleOctaveKey(key);
        }

        if (!key.IsDown)
        {
            return _down.Remove(key.Key, out int released)
                ? new KeyAction(KeyActionType.NoteOff, released)
                : new KeyAction(KeyActionType.Consumed);
        }

        if (key.IsRepeat || _down.ContainsKey(key.Key))
        {
            return new KeyAction(KeyActionType.Consumed);
        }

        // オクターブは 1～7 に制限しているため、ノート番号は必ず 24～111 に収まる
        int note = NoteOf(_octave, Offsets[key.Key]);
        _down[key.Key] = note;
        return new KeyAction(KeyActionType.NoteOn, note);
    }

    /// <summary>押されているキーをすべて離したことにする（タブ切替時など）。</summary>
    /// <returns>止めるべきノート番号</returns>
    public IReadOnlyList<int> ReleaseAll()
    {
        int[] notes = _down.Values.ToArray();
        _down.Clear();
        return notes;
    }

    private KeyAction HandleOctaveKey(KeyInput key)
    {
        if (!key.IsDown || key.IsRepeat)
        {
            return new KeyAction(KeyActionType.Consumed);
        }

        int before = _octave;
        Octave += key.Key == "X" ? 1 : -1;
        return before == _octave ? new KeyAction(KeyActionType.Consumed) : new KeyAction(KeyActionType.OctaveChanged);
    }
}
