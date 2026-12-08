namespace MusicSoftware.Sequencer.Notation;

/// <summary>五線譜の音部記号の選び方。</summary>
public enum ClefMode
{
    /// <summary>自動（音の平均の高さが C4 以上ならト音記号、それより低ければヘ音記号）</summary>
    Auto,

    /// <summary>ト音記号</summary>
    Treble,

    /// <summary>ト音記号（1オクターブ下げて読む。ギター用）</summary>
    Treble8vb,

    /// <summary>ヘ音記号</summary>
    Bass,

    /// <summary>大譜表（C4 以上はト音記号、それより低い音はヘ音記号）</summary>
    Grand,
}

/// <summary>トラックごとの楽譜・TAB譜の設定（.msproj に保存する）。</summary>
public sealed class TrackNotation
{
    /// <summary>音部記号の選び方</summary>
    public ClefMode Clef { get; set; } = ClefMode.Auto;

    /// <summary>チューニングの名前（プリセット名、または「カスタム」）</summary>
    public string TuningName { get; set; } = TabTunings.GuitarStandard.Name;

    /// <summary>開放弦のノート番号（1弦から順。4～8本）</summary>
    public List<int> TuningNotes { get; set; } = TabTunings.GuitarStandard.OpenNotes.ToList();

    /// <summary>譜面に挿入したコードダイアグラム</summary>
    public List<ChordDiagramMark> ChordDiagrams { get; set; } = new();
}

/// <summary>譜面に挿入したコードダイアグラム1つ。</summary>
public sealed class ChordDiagramMark
{
    /// <summary>空のものを作る（JSON 読み込み用）。</summary>
    public ChordDiagramMark()
    {
    }

    /// <summary>値を指定して作る。</summary>
    public ChordDiagramMark(long tick, string chordName, IEnumerable<int> frets)
    {
        Tick = tick;
        ChordName = chordName;
        Frets = frets.ToList();
    }

    /// <summary>位置（ティック）</summary>
    public long Tick { get; set; }

    /// <summary>コード名（例 "Am7"）</summary>
    public string ChordName { get; set; } = string.Empty;

    /// <summary>押さえるフレット（1弦から順。0＝開放、-1＝弾かない）</summary>
    public List<int> Frets { get; set; } = new();
}
