using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Export;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>選択肢（値と画面に出す名前）。</summary>
/// <typeparam name="T">値の型</typeparam>
/// <param name="Value">値</param>
/// <param name="Label">名前</param>
public sealed record Choice<T>(T Value, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>書き出しダイアログに渡す曲の様子（Issue #179）。</summary>
/// <param name="HasLoop">ループ範囲が決まっているか</param>
/// <param name="LoopLabel">ループ範囲を表す文（例「3.1～7.1」）</param>
/// <param name="SongBars">曲の小節数（小節で指定するときの終わりの初期値）</param>
/// <param name="DefaultTitle">曲名の初期値（ファイル名）</param>
public sealed record ExportSongInfo(bool HasLoop, string LoopLabel, int SongBars, string DefaultTitle)
{
    /// <summary>曲の様子が分からないとき（ループなし・1小節・曲名なし）</summary>
    public static ExportSongInfo Empty { get; } = new(false, string.Empty, 1, string.Empty);

    /// <summary>曲から作る。</summary>
    public static ExportSongInfo From(Model.SequencerProject project, string defaultTitle)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new ExportSongInfo(ExportRange.HasLoop(project), LoopText(project), ExportRange.SongBars(project), defaultTitle ?? string.Empty);
    }

    /// <summary>ループ範囲を「小節.拍～小節.拍」で表す（範囲がなければ空）。</summary>
    internal static string LoopText(Model.SequencerProject project)
    {
        if (!ExportRange.HasLoop(project))
        {
            return string.Empty;
        }

        return $"{Position(project, project.Loop.StartTick)}～{Position(project, project.Loop.EndTick)}";
    }

    private static string Position(Model.SequencerProject project, long tick)
    {
        // 「小節:拍:ティック」の小節と拍だけを使う（拍子の変化点も数える）
        string[] parts = project.BuildTimeline().FormatPosition(Math.Max(0, tick)).Split(':');
        return $"{parts[0]}.{parts[1]}";
    }
}

/// <summary>
/// 書き出しダイアログ（D-08）の状態。設定（SequencerSettings）から作り、OK で設定へ戻す。
/// </summary>
public sealed class ExportDialogViewModel : ObservableObject
{
    private readonly bool _mp3Available;
    private Choice<AudioFormat> _format;
    private int _mp3Bitrate;
    private bool _dither;
    private bool _stems;
    private bool _masteringEnabled;
    private Choice<MasteringCharacter> _character;
    private int _amount;
    private Choice<double> _target;
    private Choice<ExportRangeKind> _range;
    private int _startBar;
    private int _endBar;
    private Choice<int> _sampleRate;
    private Choice<double> _tail;
    private string _title;
    private string _artist;

    /// <summary>設定から作る（範囲外の値は既定値に直す）。</summary>
    /// <param name="settings">シーケンサーの設定</param>
    /// <param name="mp3Available">MP3 に変換できるか</param>
    /// <param name="stemCount">ステムにできるトラックの数</param>
    /// <param name="song">曲の様子（null なら分からないものとする）</param>
    public ExportDialogViewModel(SequencerSettings settings, bool mp3Available, int stemCount, ExportSongInfo? song = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _mp3Available = mp3Available;
        StemCount = stemCount;
        Song = song ?? ExportSongInfo.Empty;
        Ranges = Enum.GetValues<ExportRangeKind>().Select(k => new Choice<ExportRangeKind>(k, ExportOptions.LabelOf(k))).ToList();
        SampleRates = ExportOptions.SampleRates.Select(r => new Choice<int>(r, ExportOptions.SampleRateLabel(r))).ToList();
        Tails = ExportOptions.TailChoices.Select(t => new Choice<double>(t, ExportOptions.TailLabel(t))).ToList();
        Formats = Enum.GetValues<AudioFormat>().Select(f => new Choice<AudioFormat>(f, ExportOptions.LabelOf(f))).ToList();
        Characters = Enum.GetValues<MasteringCharacter>().Select(c => new Choice<MasteringCharacter>(c, ExportOptions.LabelOf(c))).ToList();
        Targets = MasteringPlanner.Targets.Select(t => new Choice<double>(t, TargetLabel(t))).ToList();

        _format = Formats.First(f => f.Value == ParseFormat(settings));
        _mp3Bitrate = Mp3Bitrates.Contains(settings.Mp3BitrateKbps) ? settings.Mp3BitrateKbps : 192;
        _dither = settings.ExportDither;
        _stems = settings.ExportStems;
        _masteringEnabled = settings.MasteringEnabled;
        _character = Characters.FirstOrDefault(c => c.Value.ToString() == settings.MasteringCharacter) ?? Characters[0];
        _amount = Math.Clamp(settings.MasteringAmount, 0, 100);
        _target = Targets.FirstOrDefault(t => t.Value == settings.MasteringTargetLufs) ?? Targets[0];

        // 範囲は毎回「曲全体」から（前回の部分書き出しをうっかり繰り返さないため）。小節の初期値は曲の全体
        _range = Ranges[0];
        _startBar = 1;
        _endBar = Math.Clamp(Song.SongBars, 1, ExportRange.MaxBar);
        _sampleRate = SampleRates.FirstOrDefault(r => r.Value == settings.ExportSampleRate) ?? SampleRates.First(r => r.Value == ExportOptions.InternalSampleRate);
        _tail = Tails.FirstOrDefault(t => t.Value == settings.ExportTailSeconds) ?? Tails.First(t => t.Value == IO.WavExporter.TailSeconds);
        _title = Song.DefaultTitle;
        _artist = settings.ExportArtist ?? string.Empty;
    }

    /// <summary>曲の様子</summary>
    public ExportSongInfo Song { get; }

    /// <summary>時間の範囲の種類の一覧</summary>
    public IReadOnlyList<Choice<ExportRangeKind>> Ranges { get; }

    /// <summary>周波数の一覧</summary>
    public IReadOnlyList<Choice<int>> SampleRates { get; }

    /// <summary>余韻の一覧</summary>
    public IReadOnlyList<Choice<double>> Tails { get; }

    /// <summary>時間の範囲の種類</summary>
    public Choice<ExportRangeKind> Range
    {
        get => _range;
        set
        {
            if (value is not null && SetProperty(ref _range, value))
            {
                OnPropertyChanged(nameof(IsBarsRange));
                OnPropertyChanged(nameof(RangeDescription));
                OnPropertyChanged(nameof(CanExport));
                OnPropertyChanged(nameof(Message));
            }
        }
    }

    /// <summary>小節で指定しているか（小節の欄を操作できる）</summary>
    public bool IsBarsRange => _range.Value == ExportRangeKind.Bars;

    /// <summary>開始小節（1～上限）</summary>
    public int StartBar
    {
        get => _startBar;
        set => SetBar(ref _startBar, value);
    }

    /// <summary>終了小節（1～上限。この小節の終わりまで）</summary>
    public int EndBar
    {
        get => _endBar;
        set => SetBar(ref _endBar, value);
    }

    /// <summary>選んだ範囲の説明（ループ範囲の位置など）</summary>
    public string RangeDescription => _range.Value switch
    {
        ExportRangeKind.Loop => Song.HasLoop ? $"ループ範囲：{Song.LoopLabel}（小節.拍）" : "ループ範囲が決まっていません。",
        ExportRangeKind.Bars => $"{_startBar} 小節目の頭から {_endBar} 小節目の終わりまで",
        _ => $"曲の最初から最後の音まで（{Song.SongBars} 小節）",
    };

    /// <summary>周波数</summary>
    public Choice<int> SampleRate
    {
        get => _sampleRate;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _sampleRate, value);
            }
        }
    }

    /// <summary>余韻</summary>
    public Choice<double> Tail
    {
        get => _tail;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _tail, value);
            }
        }
    }

    /// <summary>曲名（空なら書かない）</summary>
    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value ?? string.Empty);
    }

    /// <summary>作者名（空なら書かない。次回のために覚える）</summary>
    public string Artist
    {
        get => _artist;
        set => SetProperty(ref _artist, value ?? string.Empty);
    }

    /// <summary>形式の一覧</summary>
    public IReadOnlyList<Choice<AudioFormat>> Formats { get; }

    /// <summary>MP3 のビットレートの一覧（kbps）</summary>
    public IReadOnlyList<int> Mp3Bitrates { get; } = new[] { 128, 192, 256, 320 };

    /// <summary>キャラクターの一覧</summary>
    public IReadOnlyList<Choice<MasteringCharacter>> Characters { get; }

    /// <summary>目標ラウドネスの一覧</summary>
    public IReadOnlyList<Choice<double>> Targets { get; }

    /// <summary>ステムにできるトラックの数</summary>
    public int StemCount { get; }

    /// <summary>形式</summary>
    public Choice<AudioFormat> Format
    {
        get => _format;
        set
        {
            if (value is not null && SetProperty(ref _format, value))
            {
                OnPropertyChanged(nameof(IsMp3));
                OnPropertyChanged(nameof(IsDitherApplicable));
                OnPropertyChanged(nameof(CanExport));
                OnPropertyChanged(nameof(Message));
            }
        }
    }

    /// <summary>MP3 のビットレート（kbps）</summary>
    public int Mp3Bitrate
    {
        get => _mp3Bitrate;
        set
        {
            if (Mp3Bitrates.Contains(value))
            {
                SetProperty(ref _mp3Bitrate, value);
            }
        }
    }

    /// <summary>ディザをかけるか</summary>
    public bool Dither
    {
        get => _dither;
        set => SetProperty(ref _dither, value);
    }

    /// <summary>トラックごと（ステム）に書き出すか</summary>
    public bool Stems
    {
        get => _stems;
        set
        {
            if (SetProperty(ref _stems, value))
            {
                OnPropertyChanged(nameof(IsMix));
                OnPropertyChanged(nameof(IsMasteringApplicable));
                OnPropertyChanged(nameof(CanExport));
                OnPropertyChanged(nameof(Message));
            }
        }
    }

    /// <summary>ミックス全体を書き出すか（ラジオボタン用。Stems の逆）</summary>
    public bool IsMix
    {
        get => !_stems;
        set => Stems = !value;
    }

    /// <summary>マスタリング補助をかけるか</summary>
    public bool MasteringEnabled
    {
        get => _masteringEnabled;
        set
        {
            if (SetProperty(ref _masteringEnabled, value))
            {
                OnPropertyChanged(nameof(IsMasteringApplicable));
            }
        }
    }

    /// <summary>キャラクター</summary>
    public Choice<MasteringCharacter> Character
    {
        get => _character;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _character, value);
            }
        }
    }

    /// <summary>かかり具合（0～100%）</summary>
    public int Amount
    {
        get => _amount;
        set => SetProperty(ref _amount, Math.Clamp(value, 0, 100));
    }

    /// <summary>目標ラウドネス</summary>
    public Choice<double> Target
    {
        get => _target;
        set
        {
            if (value is not null)
            {
                SetProperty(ref _target, value);
            }
        }
    }

    /// <summary>MP3 を選んでいるか（ビットレートの欄を出す）</summary>
    public bool IsMp3 => _format.Value == AudioFormat.Mp3;

    /// <summary>ディザの欄が意味を持つか（16bit に落とす形式）</summary>
    public bool IsDitherApplicable => ExportOptions.UsesDither(_format.Value);

    /// <summary>マスタリング補助の細かい設定を操作できるか（ミックス全体で、オンのとき）</summary>
    public bool IsMasteringApplicable => !_stems && _masteringEnabled;

    /// <summary>書き出せるか（MP3 が使えない環境で MP3、ステムにするトラックがないときは不可）</summary>
    public bool CanExport => Message.Length == 0;

    /// <summary>書き出せない理由（書き出せるときは空）</summary>
    public string Message =>
        IsMp3 && !_mp3Available ? "この PC では MP3 に変換できません（Media Foundation がありません）。WAV か AIFF を選んでください。"
        : _stems && StemCount == 0 ? "ノートのあるトラックがないため、ステムを書き出せません。"
        : _range.Value == ExportRangeKind.Loop && !Song.HasLoop ? "ループ範囲が決まっていません。ルーラーでループ範囲を決めるか、ほかの範囲を選んでください。"
        : _range.Value == ExportRangeKind.Bars && _endBar < _startBar ? "終わりの小節は、始まりの小節と同じかそれより後にしてください。"
        : string.Empty;

    /// <summary>書き出しの設定にする。</summary>
    public ExportOptions ToOptions()
    {
        MasteringOptions? mastering = !_stems && _masteringEnabled
            ? new MasteringOptions(_character.Value, _amount / 100.0, _target.Value)
            : null;
        ExportRange range = _range.Value switch
        {
            ExportRangeKind.Loop => ExportRange.Loop,
            ExportRangeKind.Bars => ExportRange.Bars(_startBar, _endBar),
            _ => ExportRange.Whole,
        };
        var tags = new AudioTags(_title.Trim(), _artist.Trim());
        return new ExportOptions(_format.Value, _mp3Bitrate, _dither, _stems ? ExportScope.Stems : ExportScope.Mix, mastering)
        {
            Range = range,
            SampleRate = _sampleRate.Value,
            TailSeconds = _tail.Value,
            Tags = tags.IsEmpty ? null : tags,
        };
    }

    /// <summary>設定へ戻す。</summary>
    public void SaveTo(SequencerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.ExportFormat = _format.Value.ToString();
        settings.ExportBits = ExportOptions.BitsOf(_format.Value) == 24 ? 24 : 16;
        settings.Mp3BitrateKbps = _mp3Bitrate;
        settings.ExportDither = _dither;
        settings.ExportStems = _stems;
        settings.MasteringEnabled = _masteringEnabled;
        settings.MasteringCharacter = _character.Value.ToString();
        settings.MasteringAmount = _amount;
        settings.MasteringTargetLufs = _target.Value;
        settings.ExportSampleRate = _sampleRate.Value;
        settings.ExportTailSeconds = _tail.Value;
        settings.ExportArtist = _artist.Trim();
    }

    /// <summary>小節を範囲（1～上限）に収めて設定する。</summary>
    private void SetBar(ref int field, int value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, Math.Clamp(value, 1, ExportRange.MaxBar), propertyName))
        {
            OnPropertyChanged(nameof(RangeDescription));
            OnPropertyChanged(nameof(CanExport));
            OnPropertyChanged(nameof(Message));
        }
    }

    /// <summary>設定の形式を読む。名前がなければ以前の ExportBits（24 なら WAV 24bit）から決める。</summary>
    internal static AudioFormat ParseFormat(SequencerSettings settings)
    {
        if (settings.ExportFormat is not null && Enum.TryParse(settings.ExportFormat, out AudioFormat format) && Enum.IsDefined(format))
        {
            return format;
        }

        return settings.ExportFormat is null && settings.ExportBits == 24 ? AudioFormat.Wav24 : AudioFormat.Wav16;
    }

    internal static string TargetLabel(double lufs) => lufs switch
    {
        -14 => "-14 LUFS（配信向け）",
        -11 => "-11 LUFS（やや大きめ）",
        _ => $"{lufs:0} LUFS（大きめ）",
    };
}
