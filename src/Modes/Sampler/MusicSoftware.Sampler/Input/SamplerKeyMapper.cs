using MusicSoftware.Core.Modes;
using MusicSoftware.Sampler.Engine;

namespace MusicSoftware.Sampler.Input;

/// <summary>PC キーボードの操作の結果の種類</summary>
public enum SamplerKeyActionType
{
    /// <summary>サンプラーでは使わないキー（シェルへ回す）</summary>
    NotHandled,

    /// <summary>サンプラーのキーだが何もしない（キーリピートなど）</summary>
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
public readonly record struct SamplerKeyAction(SamplerKeyActionType Type, int Note = -1);

/// <summary>
/// PC キーボードの割り当て。
/// パッドのとき：1 2 3 4 / Q W E R / A S D F / Z X C V がパッド 1～16（上の段から）。
/// 鍵盤のとき：シンセと同じ A=C … P=D#（オクターブ 4 で A=C4）、Z/X でオクターブ −/+。
/// Ctrl・Alt 付きとキーリピートは扱わない。押したときのノートを覚えておき、途中で切り替えても正しい音を止める。
/// </summary>
public sealed class SamplerKeyMapper
{
    /// <summary>オクターブの最小値</summary>
    public const int MinOctave = 1;

    /// <summary>オクターブの最大値</summary>
    public const int MaxOctave = 7;

    /// <summary>オクターブの既定値</summary>
    public const int DefaultOctave = 4;

    /// <summary>パッドのキー（パッド 1 から順に）</summary>
    public static readonly IReadOnlyList<string> PadKeys = new[]
    {
        "D1", "D2", "D3", "D4", "Q", "W", "E", "R", "A", "S", "D", "F", "Z", "X", "C", "V",
    };

    private static readonly Dictionary<string, int> KeyboardOffsets = new(StringComparer.Ordinal)
    {
        ["A"] = 0, ["W"] = 1, ["S"] = 2, ["E"] = 3, ["D"] = 4, ["F"] = 5, ["T"] = 6, ["G"] = 7,
        ["Y"] = 8, ["H"] = 9, ["U"] = 10, ["J"] = 11, ["K"] = 12, ["O"] = 13, ["L"] = 14, ["P"] = 15,
    };

    private readonly Dictionary<string, int> _down = new(StringComparer.Ordinal);
    private int _octave = DefaultOctave;

    /// <summary>鳴らし方</summary>
    public SamplerPlayStyle Style { get; set; } = SamplerPlayStyle.Pads;

    /// <summary>オクターブ（1～7。範囲外は丸める）</summary>
    public int Octave
    {
        get => _octave;
        set => _octave = Math.Clamp(value, MinOctave, MaxOctave);
    }

    /// <summary>画面に出すパッドのキー名（"D1" は "1" と表示）</summary>
    public static string PadKeyLabel(int pad) => PadKeys[pad].StartsWith('D') && PadKeys[pad].Length == 2 ? PadKeys[pad][1..] : PadKeys[pad];

    /// <summary>キー入力を解釈する。</summary>
    public SamplerKeyAction Handle(KeyInput key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Ctrl || key.Alt)
        {
            return new SamplerKeyAction(SamplerKeyActionType.NotHandled);
        }

        // 離したときは、押したときの割り当てで止める（途中で鳴らし方を変えても止まるように）
        if (!key.IsDown)
        {
            if (_down.Remove(key.Key, out int released))
            {
                return new SamplerKeyAction(SamplerKeyActionType.NoteOff, released);
            }

            return IsMappedKey(key.Key) ? new SamplerKeyAction(SamplerKeyActionType.Consumed) : new SamplerKeyAction(SamplerKeyActionType.NotHandled);
        }

        if (!IsMappedKey(key.Key))
        {
            return new SamplerKeyAction(SamplerKeyActionType.NotHandled);
        }

        if (key.IsRepeat || _down.ContainsKey(key.Key))
        {
            return new SamplerKeyAction(SamplerKeyActionType.Consumed);
        }

        if (Style == SamplerPlayStyle.Keyboard && (key.Key == "Z" || key.Key == "X"))
        {
            int before = _octave;
            Octave += key.Key == "X" ? 1 : -1;
            return before == _octave ? new SamplerKeyAction(SamplerKeyActionType.Consumed) : new SamplerKeyAction(SamplerKeyActionType.OctaveChanged);
        }

        int note = Style == SamplerPlayStyle.Pads
            ? SamplerEngine.NoteOfPad(IndexOf(key.Key))
            : (_octave + 1) * 12 + KeyboardOffsets[key.Key];
        _down[key.Key] = note;
        return new SamplerKeyAction(SamplerKeyActionType.NoteOn, note);
    }

    /// <summary>押されているキーをすべて離したことにする（タブ切替時など）。止めるべきノートを返す。</summary>
    public IReadOnlyList<int> ReleaseAll()
    {
        int[] notes = _down.Values.ToArray();
        _down.Clear();
        return notes;
    }

    private static int IndexOf(string key)
    {
        for (int i = 0; i < PadKeys.Count; i++)
        {
            if (PadKeys[i] == key)
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsMappedKey(string key) => Style == SamplerPlayStyle.Pads
        ? IndexOf(key) >= 0
        : KeyboardOffsets.ContainsKey(key) || key == "Z" || key == "X";
}
