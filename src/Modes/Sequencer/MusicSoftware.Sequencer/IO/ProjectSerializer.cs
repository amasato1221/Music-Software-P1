using System.Text.Json;
using MusicSoftware.Sequencer.Accompaniment;
using MusicSoftware.Sequencer.Automation;
using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;
using MusicSoftware.Sequencer.Notation;

namespace MusicSoftware.Sequencer.IO;

/// <summary>.msproj（JSON）の保存・読み込み。</summary>
public static class ProjectSerializer
{
    /// <summary>ファイルの拡張子</summary>
    public const string Extension = ".msproj";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>JSON 文字列にする。</summary>
    public static string Serialize(SequencerProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        // テンポ・拍子の変化点か、曲のテンポに合わせる音声クリップ（Issue #166）がある曲だけ版 3 にする
        // （版 2 までのアプリはどちらも知らないので、黙って違う速さで鳴らさずに「更新してください」と出させる）
        project.Version = project.RequiredVersion;
        return JsonSerializer.Serialize(project, Options);
    }

    /// <summary>JSON 文字列から読み込み、範囲外の値は直す。</summary>
    /// <exception cref="InvalidDataException">JSON として読めない、または対応していない版</exception>
    public static SequencerProject Deserialize(string json)
    {
        SequencerProject? project;
        try
        {
            project = JsonSerializer.Deserialize<SequencerProject>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("プロジェクトファイルが壊れています。", ex);
        }

        if (project is null)
        {
            throw new InvalidDataException("プロジェクトファイルが空です。");
        }

        if (project.Version > SequencerProject.CurrentVersion)
        {
            throw new InvalidDataException("新しい版のソフトで作られたプロジェクトです。ソフトを更新してください。");
        }

        if (project.TicksPerQuarter != SequencerProject.Ppq)
        {
            throw new InvalidDataException($"4分音符のティック数が {SequencerProject.Ppq} ではありません。");
        }

        Normalize(project);
        return project;
    }

    /// <summary>
    /// トラックを丸ごと写す（ノート・音声クリップ・インサート・送り・オートメーション・楽譜の設定も含む。保存と同じ形で写すので、元と中身を共有しない）。
    /// インサートの ID は曲の中で重ならないよう新しくする（エフェクトの部品は ID で探すため）。
    /// </summary>
    public static SequencerTrack CloneTrack(SequencerTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        SequencerTrack copy = JsonSerializer.Deserialize<SequencerTrack>(JsonSerializer.Serialize(track, Options), Options)!;
        foreach (InsertSlot slot in copy.Inserts)
        {
            slot.Id = Guid.NewGuid().ToString("N");
        }

        return copy;
    }

    /// <summary>ファイルへ保存する（UTF-8）。一時ファイルに書いてから置き換える。</summary>
    public static void Save(SequencerProject project, string path)
    {
        string json = Serialize(project);
        string temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>ファイルから読み込む。</summary>
    public static SequencerProject Load(string path) => Deserialize(File.ReadAllText(path));

    /// <summary>範囲外の値を直す。</summary>
    internal static void Normalize(SequencerProject project)
    {
        project.Tempo = SequencerProject.ClampTempo(project.Tempo);
        project.Numerator = Math.Clamp(project.Numerator, 1, 32);
        if (!SequencerProject.IsValidDenominator(project.Denominator))
        {
            project.Denominator = 4;
        }

        NormalizeTimeChanges(project);

        project.Loop ??= new LoopRange();
        project.KeyRoot = Scales.Mod12(project.KeyRoot);
        project.ScaleName = Scales.Find(project.ScaleName)?.Name ?? Scales.Major.Name;
        if (!Enum.IsDefined(project.PlacementLimit))
        {
            project.PlacementLimit = PlacementLimit.None;
        }

        // コードトラック（旧ファイルにはない）。読めないコードは除き、重なりを直す
        project.ChordTrack = ChordTrack.Normalize(project.ChordTrack);
        NormalizeMarkers(project);

        project.Tracks = (project.Tracks ?? new List<SequencerTrack>()).Where(t => t is not null).Take(SequencerProject.MaxTracks).ToList();
        if (project.Tracks.Count == 0)
        {
            project.Tracks.Add(new SequencerTrack { Name = "トラック 1" });
        }

        foreach (SequencerTrack track in project.Tracks)
        {
            track.Name ??= "トラック";
            track.Volume = Math.Clamp(track.Volume, 0f, 1f);
            track.Pan = Math.Clamp(track.Pan, 0f, 1f);
            if (track.Color is { } color && (color < 0 || color >= MusicSoftware.Core.Theme.TrackColors.Count))
            {
                track.Color = null;
            }

            if (track.StepNote is < 0 or > 127)
            {
                track.StepNote = null;
            }

            if (track.Accompaniment is { } accompaniment)
            {
                track.Accompaniment = AccompanimentCatalog.Normalize(accompaniment);
            }

            track.Notes = (track.Notes ?? new List<NoteEvent>())
                .Where(n => n is not null && n.StartTick >= 0 && n.LengthTicks > 0 && n.Note >= 0 && n.Note <= 127)
                .ToList();
            foreach (NoteEvent note in track.Notes)
            {
                note.Velocity = Math.Clamp(note.Velocity, 1, 127);
                if (note.TabString is < 1 or > TabTunings.MaxStrings)
                {
                    note.TabString = null;
                }
            }

            NormalizeClips(track);
            NormalizeNotation(track);
            NormalizeAutomation(track);
        }

        MixerEditing.Normalize(project);

        // 版はクリップを直したあとに決める（曲のテンポに合わせるクリップでも版 3 になる。Issue #166）
        project.Version = project.RequiredVersion;
    }

    /// <summary>
    /// テンポ・拍子の変化点を直す（Issue #164。版 2 までのファイルにはないので空になる）。
    /// テンポは位置 1 以上・20～300 BPM、拍子は小節 1 以上・分子 1～32・分母 2/4/8/16（それ以外は 4）にし、位置の順に並べる。
    /// 同じ位置に 2 つあれば後のものを使い、前と同じ値の変化点（変わらない点）は捨てる。
    /// </summary>
    internal static void NormalizeTimeChanges(SequencerProject project)
    {
        var tempos = new SortedDictionary<long, double>();
        foreach (TempoChange change in (project.TempoChanges ?? new List<TempoChange>()).Where(c => c is not null && c.Tick > 0 && double.IsFinite(c.Bpm)))
        {
            tempos[change.Tick] = SequencerProject.ClampTempo(Math.Round(change.Bpm, 2));
        }

        project.TempoChanges = new List<TempoChange>();
        double previousBpm = project.Tempo;
        foreach ((long tick, double bpm) in tempos)
        {
            if (Math.Abs(bpm - previousBpm) > 1e-9)
            {
                project.TempoChanges.Add(new TempoChange(tick, bpm));
            }

            previousBpm = bpm;
        }

        var meters = new SortedDictionary<int, (int Num, int Den)>();
        foreach (MeterChange change in (project.MeterChanges ?? new List<MeterChange>()).Where(c => c is not null && c.BarIndex > 0))
        {
            meters[change.BarIndex] = (Math.Clamp(change.Numerator, 1, 32), SequencerProject.IsValidDenominator(change.Denominator) ? change.Denominator : 4);
        }

        project.MeterChanges = new List<MeterChange>();
        (int Num, int Den) previous = (project.Numerator, project.Denominator);
        foreach ((int bar, (int num, int den)) in meters)
        {
            if ((num, den) != previous)
            {
                project.MeterChanges.Add(new MeterChange(bar, num, den));
            }

            previous = (num, den);
        }
    }

    /// <summary>
    /// マーカーを直す（Issue #163。旧ファイルにはないので空になる）。位置が負・名前が空のものは捨て、名前は前後の空白を取って
    /// <see cref="SongMarker.MaxNameLength"/> 文字までにし、位置の順に並べる（同じ位置に 2 つあれば後のものを使う）。
    /// </summary>
    internal static void NormalizeMarkers(SequencerProject project)
    {
        var markers = new SortedDictionary<long, SongMarker>();
        foreach (SongMarker marker in (project.Markers ?? new List<SongMarker>()).Where(m => m is not null && m.Tick >= 0))
        {
            if (SongMarker.CleanName(marker.Name) is { } name)
            {
                marker.Name = name;
                markers[marker.Tick] = marker;
            }
        }

        project.Markers = markers.Values.ToList();
    }

    /// <summary>
    /// トラックの種類と音声クリップを直す（版1のファイルには種類もクリップもないので MIDI トラックになる）。
    /// 場所が空のクリップ・位置が負のクリップは捨て、長さ・使い始め・フェード・音量を直す（<see cref="AudioClipRegion.Normalize"/>。長さは再生時にファイルから求め直す）。
    /// 音声トラックはノートと楽器の設定を持たず、MIDI トラックはクリップを持たない。
    /// </summary>
    internal static void NormalizeClips(SequencerTrack track)
    {
        if (!Enum.IsDefined(track.Kind))
        {
            track.Kind = TrackKind.Midi;
        }

        track.Clips = (track.Clips ?? new List<AudioClipRegion>())
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.FilePath) && c.StartTick >= 0)
            .ToList();
        foreach (AudioClipRegion clip in track.Clips)
        {
            clip.Name ??= Path.GetFileNameWithoutExtension(clip.FilePath);
            clip.Normalize();
        }

        if (track.IsAudio)
        {
            track.Notes.Clear();
            track.StepNote = null;
            track.IsDrum = false;
            track.InstrumentPreset = null;
            track.InstrumentPlugin = null;
            track.Accompaniment = null;
        }
        else
        {
            track.Clips.Clear();
        }
    }

    /// <summary>
    /// オートメーションを直す。ID が空のレーンと、同じパラメーターの2本目以降のレーンは捨てる。
    /// 点は値を 0～1、位置を 0 以上に直して位置の順に並べる。
    /// </summary>
    internal static void NormalizeAutomation(SequencerTrack track)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        track.Automation = (track.Automation ?? new List<AutomationLane>())
            .Where(l => l is not null && !string.IsNullOrWhiteSpace(l.ParameterId) && seen.Add(l.ParameterId))
            .ToList();
        foreach (AutomationLane lane in track.Automation)
        {
            lane.Points = AutomationCurve.Normalize(lane.Points);
        }
    }

    /// <summary>楽譜・TAB譜の設定の範囲外の値を直す（古いファイルには設定がないので既定値にする）。</summary>
    private static void NormalizeNotation(SequencerTrack track)
    {
        track.Notation ??= new TrackNotation();
        TrackNotation n = track.Notation;
        if (!Enum.IsDefined(n.Clef))
        {
            n.Clef = ClefMode.Auto;
        }

        if (!TabTunings.IsValid(n.TuningNotes))
        {
            n.TuningNotes = TabTunings.GuitarStandard.OpenNotes.ToList();
            n.TuningName = TabTunings.GuitarStandard.Name;
        }

        n.TuningName ??= TabTunings.FindByNotes(n.TuningNotes)?.Name ?? TabTunings.CustomName;
        n.ChordDiagrams = (n.ChordDiagrams ?? new List<ChordDiagramMark>())
            .Where(d => d is not null && d.Tick >= 0 && !string.IsNullOrWhiteSpace(d.ChordName) && d.Frets is not null)
            .ToList();
    }
}
