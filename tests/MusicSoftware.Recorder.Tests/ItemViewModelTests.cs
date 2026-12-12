using System.ComponentModel;
using MusicSoftware.Recorder.Effects;
using MusicSoftware.Recorder.Library;
using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>EffectParameterViewModel / EffectViewModel / RecordingItemViewModel / EndNotifyingSampleProvider のテスト。</summary>
public class ItemViewModelTests
{
    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new EffectParameterViewModel(null!));
        Assert.Throws<ArgumentNullException>(() => new EffectViewModel(null!));
        Assert.Throws<ArgumentNullException>(() => new RecordingItemViewModel(null!));
    }

    [Fact]
    public void パラメーター_値を変えると通知_同じ値や範囲外で変わらなければ通知しない()
    {
        var p = new EffectParameter { Key = "k", Name = "時間", Min = 0, Max = 100, Default = 50, Unit = "ms" };
        p.Value = 50;
        var vm = new EffectParameterViewModel(p);
        Assert.Equal(("時間", 0.0, 100.0, 50.0), (vm.Name, vm.Min, vm.Max, vm.Default));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Value = 50;
        Assert.Empty(changed);
        vm.Value = 70;
        Assert.Equal(new[] { "Value", "ValueText" }, changed);
        Assert.Equal(70, vm.Value);
        vm.Value = 200;   // 100 に収まる → 変わったので通知
        vm.Value = 300;   // 100 のまま → 通知しない
        Assert.Equal(4, changed.Count);
        Assert.Same(p, vm.Parameter);
    }

    [Theory]
    [InlineData(350f, "ms", "350 ms")]    // 10 以上
    [InlineData(-12f, "dB", "-12 dB")]    // 絶対値が 10 以上
    [InlineData(4f, ":1", "4 :1")]        // 10 未満の整数
    [InlineData(1.5f, "秒", "1.5 秒")]    // 10 未満の小数
    [InlineData(2.25f, "", "2.3")]        // 単位なし
    public void パラメーター_値の表示(float value, string unit, string expected)
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = -100, Max = 1000, Default = 0, Unit = unit };
        p.Value = value;
        Assert.Equal(expected, new EffectParameterViewModel(p).ValueText);
    }

    // 選択肢の有無と数（ラベル表示・ホイール1回の量）の判定条件網羅
    [Theory]
    [InlineData(null, 0.1, "1")]                       // 選択肢なし → 10%、数値表示
    [InlineData(new[] { "A" }, 0.1, "A")]              // 選択肢1つ → 10%、ラベル表示
    [InlineData(new[] { "A", "B", "C" }, 0.5, "B")]    // 選択肢3つ → 1つ分、ラベル表示
    public void パラメーター_選択肢があるとラベル表示とホイールは1つ分(string[]? labels, double smallChange, string text)
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = labels is null ? 10 : labels.Length - 1, Default = 0, Labels = labels };
        p.Value = labels is null ? 1 : labels.Length - 1 > 0 ? 1 : 0;
        var vm = new EffectParameterViewModel(p);
        Assert.Equal(smallChange, vm.SmallChange, 5);
        Assert.Equal(text, vm.ValueText);
    }

    // 選択肢の有無（なし・空・あり）と数値入力の可否（Issue #127）の条件網羅
    [Theory]
    [InlineData(null, true)]                  // 選択肢なし → 数値で入力できる
    [InlineData(new string[0], true)]         // 空の選択肢 → 数値で入力できる
    [InlineData(new[] { "A", "B" }, false)]   // 選択肢あり → 名前で表示するので入力しない
    public void パラメーター_選択肢があると数値入力しない(string[]? labels, bool expected)
    {
        var p = new EffectParameter { Key = "k", Name = "n", Min = 0, Max = 1, Default = 0, Labels = labels };
        Assert.Equal(expected, new EffectParameterViewModel(p).AcceptsNumberInput);
    }

    [Fact]
    public void エフェクト_ONOFFを変えると通知_同じ値は通知しない()
    {
        var effect = new ReverbEffect();
        var vm = new EffectViewModel(effect);
        Assert.Equal("リバーブ", vm.Name);
        Assert.Equal(3, vm.Parameters.Count);
        int count = 0;
        vm.PropertyChanged += (_, _) => count++;
        vm.Enabled = true;
        Assert.Equal(0, count);
        vm.Enabled = false;
        Assert.False(effect.Enabled);
        Assert.False(vm.Enabled);
        Assert.Equal(1, count);
    }

    [Fact]
    public void 録音の行_表示()
    {
        var info = new RecordingInfo(Path.Combine("x", "録音.WAV"), "録音.WAV", TimeSpan.FromSeconds(83), 2048, new DateTime(2026, 12, 7, 10, 15, 0));
        var vm = new RecordingItemViewModel(info);
        Assert.Equal("1:23", vm.DurationText);
        Assert.Equal("2 KB", vm.SizeText);
        Assert.Equal("2026/12/07 10:15", vm.ModifiedText);
        Assert.True(vm.IsWav);
        Assert.Equal(info.FilePath, vm.FilePath);
        Assert.Equal("録音.WAV", vm.FileName);
        Assert.Same(info, vm.Info);

        var mp3 = new RecordingItemViewModel(info with { FilePath = "a.mp3", Duration = null, SizeBytes = 3 * 1024 * 1024 + 512 * 1024 });
        Assert.Equal("--:--", mp3.DurationText);
        Assert.Equal("3.5 MB", mp3.SizeText);
        Assert.False(mp3.IsWav);
    }

    [Fact]
    public void 録音の行_1時間以上は時分秒()
    {
        Assert.Equal("1:02:03", RecordingItemViewModel.FormatDuration(new TimeSpan(1, 2, 3)));
        Assert.Equal("59:59", RecordingItemViewModel.FormatDuration(new TimeSpan(0, 59, 59)));
    }

    [Fact]
    public void 終わりを知らせる音源_読み終わりで1回だけ知らせる()
    {
        int ended = 0;
        var p = new EndNotifyingSampleProvider(new ArraySampleProvider(new float[3], 1000, 1), () => ended++);
        Assert.Equal(1000, p.WaveFormat.SampleRate);
        var buffer = new float[2];
        Assert.Equal(2, p.Read(buffer));
        Assert.Equal(1, p.Read(buffer));
        Assert.Equal(0, ended);
        Assert.Equal(0, p.Read(buffer));
        Assert.Equal(0, p.Read(buffer));
        Assert.Equal(1, ended);
    }
}
