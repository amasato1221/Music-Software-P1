using MusicSoftware.Audio.Plugins;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.Model;

/// <summary>シーケンサーのソングデータ（.msproj に保存する内容）。</summary>
public sealed class SequencerProject
{
    /// <summary>ファイル形式の版数（2：音声トラックを追加、3：テンポ・拍子の変化点を追加）</summary>
    public const int CurrentVersion = 3;

    /// <summary>
    /// テンポ・拍子の変化点がない曲を保存するときの版数（Issue #164）。変化点がなければ版 2 のアプリでもそのまま開けるので 2 のままにする。
    /// </summary>
    public const int VersionWithoutTimeChanges = 2;

    /// <summary>4分音符あたりのティック数（固定）</summary>
    public const int Ppq = 480;

    /// <summary>トラック数の上限（Issue #117 で 16 から 32 に変更。MIDI チャンネルに縛られない内部の音源のため）</summary>
    public const int MaxTracks = 32;

    /// <summary>テンポの下限</summary>
    public const double MinTempo = 20;

    /// <summary>テンポの上限</summary>
    public const double MaxTempo = 300;

    /// <summary>ファイル形式の版数</summary>
    public int Version { get; set; } = VersionWithoutTimeChanges;

    /// <summary>曲の最初のテンポ（BPM）。途中の変化は <see cref="TempoChanges"/></summary>
    public double Tempo { get; set; } = 120;

    /// <summary>曲の最初の拍子の分子。途中の変化は <see cref="MeterChanges"/></summary>
    public int Numerator { get; set; } = 4;

    /// <summary>曲の最初の拍子の分母（2,4,8,16）</summary>
    public int Denominator { get; set; } = 4;

    /// <summary>曲の途中のテンポの変化点（位置の順、位置は 1 以上。Issue #164。旧ファイルでは空）</summary>
    public List<TempoChange> TempoChanges { get; set; } = new();

    /// <summary>曲の途中の拍子の変化点（小節の順、番号は 1 以上。Issue #164。旧ファイルでは空）</summary>
    public List<MeterChange> MeterChanges { get; set; } = new();

    /// <summary>4分音符あたりのティック数</summary>
    public int TicksPerQuarter { get; set; } = Ppq;

    /// <summary>トラック（1～<see cref="MaxTracks"/>）</summary>
    public List<SequencerTrack> Tracks { get; set; } = new();

    /// <summary>ループ範囲</summary>
    public LoopRange Loop { get; set; } = new();

    /// <summary>キーの主音（0=C～11=B）</summary>
    public int KeyRoot { get; set; }

    /// <summary>キーのスケール（Scales の表示名）</summary>
    public string ScaleName { get; set; } = Scales.Major.Name;

    /// <summary>ピアノロールで手で置ける音の制限</summary>
    public PlacementLimit PlacementLimit { get; set; } = PlacementLimit.None;

    /// <summary>コードトラック（曲のコード進行。位置順で重ならない）。旧ファイルでは空</summary>
    public List<ChordRegion> ChordTrack { get; set; } = new();

    /// <summary>マーカー（位置の順。Issue #163。旧ファイルでは空）</summary>
    public List<SongMarker> Markers { get; set; } = new();

    /// <summary>ミキサーの全体設定（バス・マスター）</summary>
    public MixerSettings Mixer { get; set; } = new();

    /// <summary>
    /// チャンネルラックのスイング（0～100%）。ステップ入力の行の裏の 16 分音符を遅らせる（<see cref="Engine.StepSwing"/>）。
    /// 旧ファイルには無く 0（まっすぐ）になる
    /// </summary>
    public int Swing { get; set; }

    /// <summary>曲の最初の 1 拍のティック数（分母が8なら8分音符が1拍）。途中で拍子が変わる曲では <see cref="BuildTimeline"/> で位置ごとに求める</summary>
    public long TicksPerBeat => (long)TicksPerQuarter * 4 / Denominator;

    /// <summary>曲の最初の 1 小節のティック数。途中で拍子が変わる曲では <see cref="BuildTimeline"/> で位置ごとに求める</summary>
    public long TicksPerBar => TicksPerBeat * Numerator;

    /// <summary>テンポ・拍子の変化点があるか（あれば版 3 で保存する）</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasTimeChanges => TempoChanges.Count > 0 || MeterChanges.Count > 0;

    /// <summary>曲のテンポに合わせて伸び縮みさせる音声クリップがあるか（あれば版 3 で保存する。Issue #166）</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasTempoSyncedClips => Tracks.Any(t => t.Clips.Any(c => c.IsTempoSynced));

    /// <summary>
    /// 保存するときの版数（変化点か曲のテンポに合わせるクリップがあれば <see cref="CurrentVersion"/>、なければ <see cref="VersionWithoutTimeChanges"/>）。
    /// 古い版のアプリが違う速さで鳴らさないよう、どちらかがあれば開けない版にする
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int RequiredVersion => HasTimeChanges || HasTempoSyncedClips ? CurrentVersion : VersionWithoutTimeChanges;

    /// <summary>最後のノート・音声クリップの終わりのティック（どちらもなければ 0）</summary>
    public long EndTick
    {
        get
        {
            long notes = Tracks.SelectMany(t => t.Notes).Select(n => n.EndTick).DefaultIfEmpty(0).Max();
            if (!Tracks.Any(t => t.Clips.Count > 0))
            {
                return notes;
            }

            TempoMap map = BuildTempoMap();
            return Math.Max(notes, Tracks.SelectMany(t => t.Clips).Select(c => ClipEndTick(c, map)).Max());
        }
    }

    /// <summary>テンポの変化点を含めたティックと秒の換算を作る（作った後の変更は反映されない）。</summary>
    public TempoMap BuildTempoMap() => TempoMap.For(this);

    /// <summary>拍子の変化点を含めた小節とティックの換算を作る（作った後の変更は反映されない）。</summary>
    public Arrangement.BarTimeline BuildTimeline() => Arrangement.BarTimeline.For(this);

    /// <summary>
    /// 位置から秒数だけ進んだところまでのティック数（音声クリップはテンポで伸び縮みしないため、長さのティックは位置とテンポで変わる）。
    /// </summary>
    public double SecondsToTicks(long fromTick, double seconds)
    {
        TempoMap map = BuildTempoMap();
        return map.TickAfter(fromTick, seconds) - fromTick;
    }

    /// <summary>2 つの位置の間の秒数（テンポの変化点を含めて数える）。</summary>
    public double TicksToSeconds(long fromTick, double toTick) => BuildTempoMap().SecondsBetween(fromTick, toTick);

    /// <summary>
    /// 位置から秒数の間の、1 ティックあたりの平均の秒数（波形を描くため）。間でテンポが変わらなければその位置のテンポの値になる。
    /// 秒数が 0 以下ならその位置のテンポの値。
    /// </summary>
    public double SecondsPerTick(long startTick, double durationSeconds)
    {
        TempoMap map = BuildTempoMap();
        double ticks = map.TickAfter(startTick, Math.Max(0, durationSeconds)) - startTick;
        return durationSeconds > 0 ? durationSeconds / ticks : 1 / map.TicksPerSecondAt(startTick);
    }

    /// <summary>
    /// クリップのファイルの 1 ティックあたりの平均の秒数（波形を描くため）。曲のテンポに合わせるクリップは元のテンポから求める（Issue #166）。
    /// </summary>
    /// <param name="clip">クリップ</param>
    /// <param name="startTick">描くときの頭の位置（ドラッグ中は動かした先）</param>
    /// <param name="durationSeconds">描くときの長さ（秒）</param>
    public double SecondsPerTick(AudioClipRegion clip, long startTick, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return clip.IsTempoSynced ? 60.0 / (clip.SourceTempo!.Value * Ppq) : SecondsPerTick(startTick, durationSeconds);
    }

    /// <summary>音声クリップの終わりのティック（切り上げ）。</summary>
    public long ClipEndTick(AudioClipRegion clip) => ClipEndTick(clip, BuildTempoMap());

    /// <summary>音声クリップの終わりのティック（切り上げ、作っておいた換算を使う）。曲のテンポに合わせるクリップは元のテンポの拍で数える（Issue #166）。</summary>
    public static long ClipEndTick(AudioClipRegion clip, TempoMap map) =>
        (long)Math.Ceiling(ClipClock.For(clip, map).TickAfter(clip.StartTick, Math.Max(0, clip.DurationSeconds)) - 1e-6);

    /// <summary>トラック1つの新しいプロジェクトを作る。</summary>
    public static SequencerProject CreateDefault()
    {
        var project = new SequencerProject();
        project.Tracks.Add(new SequencerTrack { Name = "トラック 1" });
        return project;
    }

    /// <summary>
    /// トラックの色の番号（0 から）。色を選んだトラックはその色、選んでいないトラックは並び順（<paramref name="trackIndex"/>）の色。
    /// 範囲外の番号はそのまま返す（色は番号を色の数で割った余りで選ばれる）。
    /// </summary>
    /// <param name="trackIndex">トラックの位置（0 から）</param>
    public int ColorIndexOf(int trackIndex) =>
        trackIndex >= 0 && trackIndex < Tracks.Count && Tracks[trackIndex].Color is { } color ? color : trackIndex;

    /// <summary>テンポを範囲内に丸める。</summary>
    public static double ClampTempo(double tempo) => Math.Clamp(tempo, MinTempo, MaxTempo);

    /// <summary>拍子の分母として使える値か。</summary>
    public static bool IsValidDenominator(int denominator) => denominator is 2 or 4 or 8 or 16;
}

/// <summary>トラック1つ。</summary>
public sealed class SequencerTrack
{
    /// <summary>グループ番号の上限</summary>
    public const int MaxGroup = 8;

    /// <summary>トラック名</summary>
    public string Name { get; set; } = "トラック";

    /// <summary>音色（シンセのプリセット名。null なら既定。VST3 の楽器なら「VST3: 名前」）</summary>
    public string? InstrumentPreset { get; set; }

    /// <summary>VST3 の楽器で鳴らすときの場所・設定（内蔵の音色なら null）</summary>
    public Vst3PluginReference? InstrumentPlugin { get; set; }

    /// <summary>トラックの種類（MIDI か音声か）。旧ファイルでは MIDI</summary>
    public TrackKind Kind { get; set; } = TrackKind.Midi;

    /// <summary>音声トラックか</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsAudio => Kind == TrackKind.Audio;

    /// <summary>音声クリップ（音声トラックだけが持つ。MIDI トラックでは空）</summary>
    public List<AudioClipRegion> Clips { get; set; } = new();

    /// <summary>ドラムトラックか（MIDI のチャンネル10）</summary>
    public bool IsDrum { get; set; }

    /// <summary>
    /// ステップ入力で打ち込むノート番号（0～127）。null ならステップ入力の行にせず、ノートを小さく表示する。
    /// </summary>
    public int? StepNote { get; set; }

    /// <summary>ミュート</summary>
    public bool Mute { get; set; }

    /// <summary>ソロ</summary>
    public bool Solo { get; set; }

    /// <summary>音量（0～1）</summary>
    public float Volume { get; set; } = 0.8f;

    /// <summary>パン（0=左、0.5=中央、1=右）</summary>
    public float Pan { get; set; } = 0.5f;

    /// <summary>
    /// トラックの色（<see cref="MusicSoftware.Core.Theme.TrackColors"/> の 0 から数えた番号）。null なら並び順で決まる色（Issue #168。旧ファイルにはなく null）
    /// </summary>
    public int? Color { get; set; }

    /// <summary>ミキサーのグループ番号（0=なし、1～<see cref="MaxGroup"/>）。同じ番号のトラックは音量・ミュート・ソロが連動する</summary>
    public int Group { get; set; }

    /// <summary>インサートエフェクト（上から順にかける）</summary>
    public List<InsertSlot> Inserts { get; set; } = new();

    /// <summary>バスへの送り</summary>
    public List<TrackSend> Sends { get; set; } = new();

    /// <summary>ノート</summary>
    public List<NoteEvent> Notes { get; set; } = new();

    /// <summary>楽譜・TAB譜の設定（音部記号・チューニング・コードダイアグラム）</summary>
    public TrackNotation Notation { get; set; } = new();

    /// <summary>オートメーションのレーン（パラメーターごとに1本）</summary>
    public List<AutomationLane> Automation { get; set; } = new();

    /// <summary>パラメーターのレーン（なければ null）</summary>
    public AutomationLane? FindLane(string parameterId) => Automation.Find(l => l.ParameterId == parameterId);

    /// <summary>自動伴奏で作ったトラックならその設定（作り直しに使う）。手で作ったトラックは null</summary>
    public AccompanimentSettings? Accompaniment { get; set; }
}

/// <summary>コードトラックのコード1つ。</summary>
public sealed class ChordRegion
{
    /// <summary>空のコードを作る（JSON 読み込み用）。</summary>
    public ChordRegion()
    {
    }

    /// <summary>値を指定して作る。</summary>
    public ChordRegion(long startTick, long lengthTicks, string name)
    {
        StartTick = startTick;
        LengthTicks = lengthTicks;
        Name = name;
    }

    /// <summary>開始位置（ティック）</summary>
    public long StartTick { get; set; }

    /// <summary>長さ（ティック、1以上）</summary>
    public long LengthTicks { get; set; }

    /// <summary>コード名（例 "Am7"、"C/E"）</summary>
    public string Name { get; set; } = "C";

    /// <summary>終わりのティック</summary>
    public long EndTick => StartTick + LengthTicks;

    /// <summary>複製する。</summary>
    public ChordRegion Clone() => new(StartTick, LengthTicks, Name);
}

/// <summary>自動伴奏の設定（トラックに保存し、作り直しに使う）。</summary>
public sealed class AccompanimentSettings
{
    /// <summary>演奏者（パート）</summary>
    public Accompaniment.SessionPart Part { get; set; }

    /// <summary>ジャンル</summary>
    public Accompaniment.AccompanimentGenre Genre { get; set; }

    /// <summary>スタイル（0～2）</summary>
    public int Style { get; set; }

    /// <summary>激しさ（0=シンプル～1=手数多め）</summary>
    public double Intensity { get; set; } = 0.5;

    /// <summary>強さ（0=小さめ～1=大きめ）</summary>
    public double Loudness { get; set; } = 0.5;

    /// <summary>乱数の種（「別パターン」で変わる）</summary>
    public int Seed { get; set; }

    /// <summary>複製する。</summary>
    public AccompanimentSettings Clone() => (AccompanimentSettings)MemberwiseClone();
}

/// <summary>ノート1つ。編集の対象を参照で区別するためクラスにしている。</summary>
public sealed class NoteEvent
{
    /// <summary>空のノートを作る（JSON 読み込み用）。</summary>
    public NoteEvent()
    {
    }

    /// <summary>値を指定して作る。</summary>
    public NoteEvent(long startTick, long lengthTicks, int note, int velocity)
    {
        StartTick = startTick;
        LengthTicks = lengthTicks;
        Note = note;
        Velocity = velocity;
    }

    /// <summary>開始位置（ティック）</summary>
    public long StartTick { get; set; }

    /// <summary>長さ（ティック、1以上）</summary>
    public long LengthTicks { get; set; }

    /// <summary>ノート番号（0～127）</summary>
    public int Note { get; set; }

    /// <summary>ベロシティ（1～127）</summary>
    public int Velocity { get; set; } = 100;

    /// <summary>TAB譜で弾く弦（1＝1弦。null なら自動で決める）</summary>
    public int? TabString { get; set; }

    /// <summary>終わりのティック</summary>
    public long EndTick => StartTick + LengthTicks;

    /// <summary>複製する。</summary>
    public NoteEvent Clone() => new(StartTick, LengthTicks, Note, Velocity) { TabString = TabString };

    /// <summary>値を写す。</summary>
    public void CopyFrom(NoteEvent other)
    {
        StartTick = other.StartTick;
        LengthTicks = other.LengthTicks;
        Note = other.Note;
        Velocity = other.Velocity;
        TabString = other.TabString;
    }
}

/// <summary>ループ範囲。</summary>
public sealed class LoopRange
{
    /// <summary>ループするか</summary>
    public bool Enabled { get; set; }

    /// <summary>開始（ティック）</summary>
    public long StartTick { get; set; }

    /// <summary>終了（ティック）。開始より後であること</summary>
    public long EndTick { get; set; } = Ppq * 16;

    private const int Ppq = SequencerProject.Ppq;

    /// <summary>ループとして有効な範囲か（有効かつ開始＜終了）。</summary>
    public bool IsActive => Enabled && EndTick > StartTick;
}
