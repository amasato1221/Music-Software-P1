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

    /// <summary>設定から作る（範囲外の値は既定値に直す）。</summary>
    /// <param name="settings">シーケンサーの設定</param>
    /// <param name="mp3Available">MP3 に変換できるか</param>
    /// <param name="stemCount">ステムにできるトラックの数</param>
    public ExportDialogViewModel(SequencerSettings settings, bool mp3Available, int stemCount)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _mp3Available = mp3Available;
        StemCount = stemCount;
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
    public bool CanExport => !(IsMp3 && !_mp3Available) && !(_stems && StemCount == 0);

    /// <summary>書き出せない理由（書き出せるときは空）</summary>
    public string Message =>
        IsMp3 && !_mp3Available ? "この PC では MP3 に変換できません（Media Foundation がありません）。WAV か AIFF を選んでください。"
        : _stems && StemCount == 0 ? "ノートのあるトラックがないため、ステムを書き出せません。"
        : string.Empty;

    /// <summary>書き出しの設定にする。</summary>
    public ExportOptions ToOptions()
    {
        MasteringOptions? mastering = !_stems && _masteringEnabled
            ? new MasteringOptions(_character.Value, _amount / 100.0, _target.Value)
            : null;
        return new ExportOptions(_format.Value, _mp3Bitrate, _dither, _stems ? ExportScope.Stems : ExportScope.Mix, mastering);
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
