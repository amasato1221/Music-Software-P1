using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>SequencerInstrumentFactory のテスト。</summary>
public sealed class SequencerInstrumentFactoryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeSynthFactory _inner = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new SequencerInstrumentFactory(null!, DrumTestUtil.Library(_dir)));
        Assert.Throws<ArgumentNullException>(() => new SequencerInstrumentFactory(_inner, null!));
    }

    [Fact]
    public void Create_ドラムの音色名はドラム音源_それ以外は元の作成元()
    {
        var factory = new SequencerInstrumentFactory(_inner, DrumTestUtil.Library(_dir));
        using (var drum = factory.Create("ドラム: エレクトロ"))
        {
            Assert.IsType<DrumPlayer>(drum);
        }

        using (var synth = factory.Create("ピアノ"))
        {
            Assert.IsType<FakeSynth>(synth);
        }

        using (var none = factory.Create())
        {
            Assert.IsType<FakeSynth>(none);
        }

        Assert.Equal(new string?[] { "ピアノ", null }, _inner.Presets);
    }

    [Fact]
    public void 音色名_シンセのあとにドラム()
    {
        DrumLibrary lib = DrumTestUtil.Library(_dir);
        var factory = new SequencerInstrumentFactory(_inner, lib);
        Assert.Same(lib, factory.Drums);
        Assert.Equal(new[] { "既定", "ピアノ", "ベース" }.Concat(lib.PresetNames), factory.PresetNames());
        Assert.True(_inner.Created.All(s => s.Disposed)); // 一覧を取るための楽器は捨てる
    }

    [Fact]
    public void IsSameKind_楽器と音色名の組み合わせ()
    {
        using var drum = new DrumPlayer(DrumTestUtil.Library(_dir));
        using var synth = new FakeSynth();
        Assert.True(SequencerInstrumentFactory.IsSameKind(drum, "ドラム: エレクトロ"));
        Assert.False(SequencerInstrumentFactory.IsSameKind(drum, "ピアノ"));
        Assert.False(SequencerInstrumentFactory.IsSameKind(synth, "ドラム: エレクトロ"));
        Assert.True(SequencerInstrumentFactory.IsSameKind(synth, "ピアノ"));
        Assert.Throws<ArgumentNullException>(() => SequencerInstrumentFactory.IsSameKind(null!, "x"));
    }
}
