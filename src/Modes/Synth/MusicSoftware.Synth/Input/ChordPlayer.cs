using MusicSoftware.Audio.Music;

namespace MusicSoftware.Synth.Input;

/// <summary>
/// 「鍵盤1つでコード」の割り当て。押した鍵盤をルートにして、選んだ種類のコードの構成音を返す。
/// 2つの鍵盤のコードに同じ音があっても途中で切れないよう、音ごとに押している数を数える。
/// 画面（UI スレッド）と MIDI スレッドの両方から呼ばれるため、ロックで保護する。
/// </summary>
public sealed class ChordPlayer
{
    /// <summary>転回形の最大値（2＝第2転回形）</summary>
    public const int MaxInversion = 2;

    private readonly object _lock = new();
    private readonly Dictionary<int, int[]> _byKey = new();
    private readonly Dictionary<int, int> _noteCount = new();
    private ChordType _type = ChordTypes.Major;
    private int _inversion;

    /// <summary>コード演奏をするか（false なら押した鍵盤の音だけ）</summary>
    public bool Enabled { get; set; }

    /// <summary>コードの種類</summary>
    public ChordType Type
    {
        get => _type;
        set => _type = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>転回形（0＝基本形、1＝第1転回形、2＝第2転回形。範囲外は丸める）</summary>
    public int Inversion
    {
        get => _inversion;
        set => _inversion = Math.Clamp(value, 0, MaxInversion);
    }

    /// <summary>
    /// コードの構成音（低い順）を求める。転回形の数だけ、いちばん低い音を1オクターブ上げる。0～127 の範囲外の音は除く。
    /// </summary>
    public static IReadOnlyList<int> BuildNotes(int key, ChordType type, int inversion)
    {
        ArgumentNullException.ThrowIfNull(type);
        var notes = new List<int>(type.Intervals.Select(i => key + i));
        for (int i = 0; i < inversion && i < notes.Count - 1; i++)
        {
            notes.Add(notes[0] + 12);
            notes.RemoveAt(0);
            notes.Sort();
        }

        return notes.Where(NoteUtil.IsValid).ToArray();
    }

    /// <summary>コード名（転回形はいちばん低い音をベースにした分数コード。例 "C/E"）。</summary>
    public static string ChordName(int key, ChordType type, int inversion)
    {
        IReadOnlyList<int> notes = BuildNotes(key, type, inversion);
        int? bass = notes.Count > 0 ? notes[0] : null;
        return new ChordSymbol(key, type, bass).Name;
    }

    /// <summary>
    /// 鍵盤を押した。新しく鳴らす音（ほかの鍵盤ですでに鳴っている音は除く）を返す。
    /// 同じ鍵盤を押したままもう一度押した場合は何も返さない。
    /// </summary>
    public IReadOnlyList<int> Press(int key)
    {
        lock (_lock)
        {
            if (_byKey.ContainsKey(key))
            {
                return Array.Empty<int>();
            }

            int[] notes = Enabled ? BuildNotes(key, _type, _inversion).ToArray() : new[] { key };
            _byKey[key] = notes;
            var started = new List<int>();
            foreach (int n in notes)
            {
                int count = _noteCount.GetValueOrDefault(n);
                _noteCount[n] = count + 1;
                if (count == 0)
                {
                    started.Add(n);
                }
            }

            return started;
        }
    }

    /// <summary>鍵盤を離した。止める音（ほかの鍵盤でまだ鳴らしている音は除く）を返す。</summary>
    public IReadOnlyList<int> Release(int key)
    {
        lock (_lock)
        {
            if (!_byKey.Remove(key, out int[]? notes))
            {
                return Array.Empty<int>();
            }

            var stopped = new List<int>();
            foreach (int n in notes)
            {
                int count = _noteCount[n] - 1;
                if (count == 0)
                {
                    _noteCount.Remove(n);
                    stopped.Add(n);
                }
                else
                {
                    _noteCount[n] = count;
                }
            }

            return stopped;
        }
    }

    /// <summary>押している鍵盤の数</summary>
    public int PressedKeyCount
    {
        get
        {
            lock (_lock)
            {
                return _byKey.Count;
            }
        }
    }
}
