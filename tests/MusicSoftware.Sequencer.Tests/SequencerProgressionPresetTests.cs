using MusicSoftware.Sequencer.Harmony;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>
/// 定番のコード進行を選んで入力する画面のデータのテスト（U-Q-PV-xx）。
/// 手で書き換えたとき選択を外す条件「¬入れ直し中 ∧ 選択あり ∧ 文字が変わった」と、
/// キー・スケールの変更で入れ直す条件「キー ∨ スケール」は、複数条件網羅で確かめる。
/// </summary>
public sealed class SequencerProgressionPresetTests : IDisposable
{
    private readonly TestEnvironment _env = new();
    private SequencerViewModel? _vm;

    private SequencerViewModel Vm => _vm ??= new SequencerViewModel(_env.CreateContext());

    private static ProgressionPreset Komuro => ProgressionPresets.All[1];

    private static ProgressionPreset Ohdo => ProgressionPresets.All[0];

    public void Dispose() => _vm?.Dispose();

    private List<string?> RecordChanges()
    {
        var names = new List<string?>();
        Vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Fact]
    public void U_Q_PV_01_初期は未選択で一覧は定番の進行()
    {
        Assert.Null(Vm.SelectedProgressionPreset);
        Assert.Same(ProgressionPresets.All, Vm.ProgressionPresets);
        Assert.Equal("C | Am | F | G7", Vm.ProgressionText);
    }

    [Fact]
    public void U_Q_PV_02_選ぶと今のキーで入り_エラーを消す()
    {
        Vm.ProgressionText = "Xyz";
        Assert.False(Vm.InputProgression());
        Assert.NotNull(Vm.ProgressionError);

        Vm.KeyRoot = 7;
        List<string?> changes = RecordChanges();
        Vm.SelectedProgressionPreset = Ohdo;
        Assert.Equal("C | D | Bm | Em", Vm.ProgressionText);
        Assert.Null(Vm.ProgressionError);
        Assert.Same(Ohdo, Vm.SelectedProgressionPreset);
        Assert.Equal(new[] { nameof(Vm.SelectedProgressionPreset), nameof(Vm.ProgressionText), nameof(Vm.ProgressionError) }, changes);
    }

    [Fact]
    public void U_Q_PV_03_同じ進行をもう一度選んでも何もしない_未選択に戻しても文字は残す()
    {
        Vm.SelectedProgressionPreset = Komuro;
        List<string?> changes = RecordChanges();
        Vm.SelectedProgressionPreset = Komuro;
        Assert.Empty(changes);

        Vm.SelectedProgressionPreset = null;
        Assert.Equal("Am | F | G | C", Vm.ProgressionText);
        Assert.Equal(new[] { nameof(Vm.SelectedProgressionPreset) }, changes);
    }

    // 選択を外す条件の複数条件網羅（¬入れ直し中 は選んだときの入れ直しで偽になる → U_Q_PV_02 で選択が残ることで確認）
    [Theory]
    [InlineData(true, true, false)]   // 選択あり・文字が変わった → 外す
    [InlineData(true, false, true)]   // 選択あり・同じ文字 → 残す
    [InlineData(false, true, false)]  // 選択なし・文字が変わった → 選択なしのまま
    [InlineData(false, false, false)] // 選択なし・同じ文字
    public void U_Q_PV_04_手で書き換えたら選択を外す(bool selected, bool changed, bool keepsSelection)
    {
        if (selected)
        {
            Vm.SelectedProgressionPreset = Komuro;
        }

        string text = changed ? "C | G" : Vm.ProgressionText;
        Vm.ProgressionText = text;
        Assert.Equal(text, Vm.ProgressionText);
        Assert.Equal(keepsSelection, Vm.SelectedProgressionPreset is not null);
    }

    [Fact]
    public void U_Q_PV_05_選んだままキーとスケールを変えると入れ直す_元に戻すでも入れ直す()
    {
        Vm.SelectedProgressionPreset = Komuro;
        Vm.KeyRoot = 2;
        Assert.Equal("Bm | G | A | D", Vm.ProgressionText);
        Vm.SelectedScale = Scales.NaturalMinor;
        Assert.Equal("Dm | Bb | C | F", Vm.ProgressionText);

        Assert.True(Vm.Undo());
        Assert.Equal("Bm | G | A | D", Vm.ProgressionText);
        Assert.True(Vm.Undo());
        Assert.Equal("Am | F | G | C", Vm.ProgressionText);
        Assert.Same(Komuro, Vm.SelectedProgressionPreset);
    }

    [Fact]
    public void U_Q_PV_06_書き換えた後や未選択のときはキーを変えても文字を変えない_キー以外の変更でも変えない()
    {
        Vm.KeyRoot = 5;
        Assert.Equal("C | Am | F | G7", Vm.ProgressionText);

        Vm.SelectedProgressionPreset = Komuro;
        Vm.Tempo = 100;
        Assert.Equal("Dm | Bb | C | F", Vm.ProgressionText);

        Vm.ProgressionText = "Dm | Bb | C | C";
        Vm.KeyRoot = 0;
        Assert.Equal("Dm | Bb | C | C", Vm.ProgressionText);
        Assert.Null(Vm.SelectedProgressionPreset);
    }

    [Fact]
    public void U_Q_PV_07_選んだ進行をピアノロールとコードトラックに入れられる()
    {
        Vm.SelectedProgressionPreset = Komuro;
        Assert.True(Vm.InputProgression());
        Assert.Equal(12, Vm.Document.SelectedTrack!.Notes.Count);

        Assert.True(Vm.Accompaniment.ProgressionToChordTrack());
        Assert.Equal(new[] { "Am", "F", "G", "C" }, Vm.Accompaniment.Regions.Select(r => r.Name));
    }
}
