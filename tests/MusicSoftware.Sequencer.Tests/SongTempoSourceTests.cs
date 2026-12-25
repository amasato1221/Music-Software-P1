using MusicSoftware.Core.Services;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests;

/// <summary>シーケンサーが録音の「曲のテンポに合わせる」へ曲のテンポと拍子を教える口（ISongTempoSource、Issue #178）。</summary>
public sealed class SongTempoSourceTests
{
    private readonly TestEnvironment _env = new();

    [Fact]
    public void 今の曲のテンポと拍子を返す_変えたら変わる()
    {
        using var module = new SequencerModule(_env.CreateContext());
        ISongTempoSource source = module;
        Assert.Equal(new SongTempo(module.Sequencer.Tempo, module.Sequencer.Numerator, module.Sequencer.Denominator), source.CurrentTempo);

        module.Sequencer.Tempo = 97.5;
        module.Sequencer.Numerator = 6;
        module.Sequencer.Denominator = 8;
        Assert.Equal(new SongTempo(97.5, 6, 8), source.CurrentTempo);
    }
}
