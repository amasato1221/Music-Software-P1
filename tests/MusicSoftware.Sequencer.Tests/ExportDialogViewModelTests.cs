using MusicSoftware.Sequencer.Export;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>ExportDialogViewModel（書き出しダイアログ）のテスト。</summary>
public class ExportDialogViewModelTests
{
    private static ExportDialogViewModel Create(SequencerSettings? s = null, bool mp3 = true, int stems = 2) => new(s ?? new SequencerSettings(), mp3, stems);

    [Fact]
    public void nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new ExportDialogViewModel(null!, true, 1));
        Assert.Throws<ArgumentNullException>(() => Create().SaveTo(null!));
    }

    [Fact]
    public void 既定値()
    {
        ExportDialogViewModel d = Create();
        Assert.Equal(AudioFormat.Wav16, d.Format.Value);
        Assert.Equal(6, d.Formats.Count);
        Assert.Equal(4, d.Characters.Count);
        Assert.Equal(new[] { "-14 LUFS（配信向け）", "-11 LUFS（やや大きめ）", "-9 LUFS（大きめ）" }, d.Targets.Select(t => t.Label));
        Assert.Equal(192, d.Mp3Bitrate);
        Assert.True(d.Dither);
        Assert.False(d.Stems);
        Assert.True(d.IsMix);
        Assert.False(d.MasteringEnabled);
        Assert.Equal(MasteringCharacter.Balanced, d.Character.Value);
        Assert.Equal(50, d.Amount);
        Assert.Equal(-14, d.Target.Value);
        Assert.Equal(2, d.StemCount);
        Assert.True(d.CanExport);
        Assert.Equal(string.Empty, d.Message);
        Assert.Equal("WAV 16bit", d.Format.ToString());
    }

    [Fact]
    public void 保存した設定を使う_範囲外は直す()
    {
        var s = new SequencerSettings
        {
            ExportFormat = "Aiff24",
            Mp3BitrateKbps = 999,
            ExportDither = false,
            ExportStems = true,
            MasteringEnabled = true,
            MasteringCharacter = "ないもの",
            MasteringAmount = 150,
            MasteringTargetLufs = -3,
        };
        ExportDialogViewModel d = Create(s);
        Assert.Equal(AudioFormat.Aiff24, d.Format.Value);
        Assert.Equal(192, d.Mp3Bitrate);
        Assert.False(d.Dither);
        Assert.True(d.Stems);
        Assert.True(d.MasteringEnabled);
        Assert.Equal(MasteringCharacter.Balanced, d.Character.Value);
        Assert.Equal(100, d.Amount);
        Assert.Equal(-14, d.Target.Value);

        s.MasteringCharacter = "Punch";
        s.MasteringAmount = -5;
        s.MasteringTargetLufs = -9;
        s.Mp3BitrateKbps = 320;
        d = Create(s);
        Assert.Equal(MasteringCharacter.Punch, d.Character.Value);
        Assert.Equal(0, d.Amount);
        Assert.Equal(-9, d.Target.Value);
        Assert.Equal(320, d.Mp3Bitrate);
    }

    // 判定条件・条件網羅：名前があるか × 読めるか × 定義済みか、名前がないとき ExportBits が 24 か
    [Theory]
    [InlineData("Mp3", 16, AudioFormat.Mp3)]
    [InlineData("ないもの", 24, AudioFormat.Wav16)]
    [InlineData("99", 24, AudioFormat.Wav16)]
    [InlineData(null, 24, AudioFormat.Wav24)]
    [InlineData(null, 16, AudioFormat.Wav16)]
    [InlineData(null, 8, AudioFormat.Wav16)]
    public void 形式の読み込み_以前のビット数を引き継ぐ(string? name, int bits, AudioFormat expected)
    {
        Assert.Equal(expected, ExportDialogViewModel.ParseFormat(new SequencerSettings { ExportFormat = name, ExportBits = bits }));
    }

    [Fact]
    public void 形式を変えると関係する表示が変わる_nullや同じ値は無視()
    {
        ExportDialogViewModel d = Create();
        var changed = new List<string?>();
        d.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        d.Format = d.Formats.First(f => f.Value == AudioFormat.Mp3);
        Assert.True(d.IsMp3);
        Assert.True(d.IsDitherApplicable);
        Assert.Contains(nameof(d.IsMp3), changed);
        Assert.Contains(nameof(d.IsDitherApplicable), changed);
        Assert.Contains(nameof(d.CanExport), changed);
        Assert.Contains(nameof(d.Message), changed);

        d.Format = d.Formats.First(f => f.Value == AudioFormat.Wav24);
        Assert.False(d.IsMp3);
        Assert.False(d.IsDitherApplicable);

        changed.Clear();
        d.Format = null!;
        d.Format = d.Formats.First(f => f.Value == AudioFormat.Wav24);
        Assert.Empty(changed);
        Assert.Equal(AudioFormat.Wav24, d.Format.Value);
    }

    [Fact]
    public void ビットレート_一覧にない値は無視()
    {
        ExportDialogViewModel d = Create();
        d.Mp3Bitrate = 320;
        d.Mp3Bitrate = 100;
        Assert.Equal(320, d.Mp3Bitrate);
        Assert.Equal(new[] { 128, 192, 256, 320 }, d.Mp3Bitrates);
    }

    [Fact]
    public void 範囲_ステムとミックスの切り替え_同じ値は通知しない()
    {
        ExportDialogViewModel d = Create();
        var changed = new List<string?>();
        d.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        d.IsMix = false;
        Assert.True(d.Stems);
        Assert.Contains(nameof(d.IsMix), changed);
        Assert.Contains(nameof(d.IsMasteringApplicable), changed);
        changed.Clear();
        d.Stems = true;
        Assert.Empty(changed);
        d.IsMix = true;
        Assert.False(d.Stems);
    }

    [Fact]
    public void マスタリングの設定_nullは無視_かかり具合は0から100()
    {
        ExportDialogViewModel d = Create();
        var changed = new List<string?>();
        d.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        d.MasteringEnabled = true;
        Assert.Contains(nameof(d.IsMasteringApplicable), changed);
        changed.Clear();
        d.MasteringEnabled = true;
        Assert.Empty(changed);

        d.Character = d.Characters[3];
        d.Character = null!;
        Assert.Equal(MasteringCharacter.Punch, d.Character.Value);
        d.Target = d.Targets[2];
        d.Target = null!;
        Assert.Equal(-9, d.Target.Value);
        d.Amount = 120;
        Assert.Equal(100, d.Amount);
        d.Amount = -1;
        Assert.Equal(0, d.Amount);
        d.Dither = false;
        Assert.False(d.Dither);
    }

    // 複数条件網羅：ステムか × マスタリング オンか
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    public void マスタリングを操作できるのはミックスでオンのときだけ(bool stems, bool enabled, bool expected)
    {
        ExportDialogViewModel d = Create();
        d.Stems = stems;
        d.MasteringEnabled = enabled;
        Assert.Equal(expected, d.IsMasteringApplicable);
        Assert.Equal(expected, d.ToOptions().Mastering is not null);
    }

    // 複数条件網羅：MP3か × MP3が使えるか × ステムか × ステムの数が0か
    [Theory]
    [InlineData(false, false, false, 0, true, "")]
    [InlineData(true, true, false, 0, true, "")]
    [InlineData(true, false, false, 2, false, "MP3")]
    [InlineData(false, false, true, 2, true, "")]
    [InlineData(false, true, true, 0, false, "ステム")]
    [InlineData(true, false, true, 0, false, "MP3")]
    [InlineData(true, true, true, 0, false, "ステム")]
    [InlineData(true, true, true, 1, true, "")]
    public void 書き出せるか_理由の表示(bool mp3, bool available, bool stems, int count, bool expected, string message)
    {
        ExportDialogViewModel d = Create(mp3: available, stems: count);
        d.Format = d.Formats.First(f => f.Value == (mp3 ? AudioFormat.Mp3 : AudioFormat.Wav16));
        d.Stems = stems;
        Assert.Equal(expected, d.CanExport);
        if (message.Length == 0)
        {
            Assert.Equal(string.Empty, d.Message);
        }
        else
        {
            Assert.Contains(message, d.Message);
        }
    }

    [Fact]
    public void 書き出しの設定にする()
    {
        ExportDialogViewModel d = Create();
        d.Format = d.Formats.First(f => f.Value == AudioFormat.Mp3);
        d.Mp3Bitrate = 256;
        d.Dither = false;
        d.MasteringEnabled = true;
        d.Character = d.Characters.First(c => c.Value == MasteringCharacter.Warm);
        d.Amount = 80;
        d.Target = d.Targets[1];
        ExportOptions o = d.ToOptions();
        Assert.Equal(new ExportOptions(AudioFormat.Mp3, 256, false, ExportScope.Mix, new MasteringOptions(MasteringCharacter.Warm, 0.8, -11)), o);

        d.Stems = true;
        Assert.Equal(ExportScope.Stems, d.ToOptions().Scope);
        Assert.Null(d.ToOptions().Mastering);
    }

    [Theory]
    [InlineData(AudioFormat.Wav24, 24)]
    [InlineData(AudioFormat.Aiff24, 24)]
    [InlineData(AudioFormat.Wav32Float, 16)]
    [InlineData(AudioFormat.Mp3, 16)]
    public void 設定へ戻す(AudioFormat format, int bits)
    {
        ExportDialogViewModel d = Create();
        d.Format = d.Formats.First(f => f.Value == format);
        d.Stems = true;
        d.MasteringEnabled = true;
        d.Character = d.Characters[2];
        d.Amount = 30;
        d.Target = d.Targets[2];
        d.Mp3Bitrate = 128;
        d.Dither = false;
        var s = new SequencerSettings();
        d.SaveTo(s);
        Assert.Equal(format.ToString(), s.ExportFormat);
        Assert.Equal(bits, s.ExportBits);
        Assert.Equal(128, s.Mp3BitrateKbps);
        Assert.False(s.ExportDither);
        Assert.True(s.ExportStems);
        Assert.True(s.MasteringEnabled);
        Assert.Equal("Warm", s.MasteringCharacter);
        Assert.Equal(30, s.MasteringAmount);
        Assert.Equal(-9, s.MasteringTargetLufs);
        Assert.Equal(format, Create(s).Format.Value);
    }
}
