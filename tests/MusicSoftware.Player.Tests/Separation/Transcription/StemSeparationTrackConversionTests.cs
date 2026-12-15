using MusicSoftware.Audio.Separation;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Tests.Separation.Transcription;

/// <summary>パート分離の画面から、トラックへの変換の画面を開く。</summary>
public sealed class StemSeparationTrackConversionTests
{
    private static readonly string Folder = Path.Combine(SeparationFixture.SaveFolder, "曲名");

    private static SeparationFixture WithStems(bool withConversion)
    {
        var f = new SeparationFixture();
        if (withConversion)
        {
            var services = new TranscriptionServices { OpenNoteModel = () => new FakeNoteModel() };
            f.TrackConversion = (StemTrackConverterRegistry.CreateDefault(services), services);
        }

        foreach (StemKind kind in new[] { StemKind.Drums, StemKind.Bass })
        {
            f.Files[Path.Combine(Folder, StemKinds.FileName(kind))] = SeparationFixture.MakeWav(new float[200]);
        }

        f.Dialogs.FolderResult = Folder;
        return f;
    }

    [Theory]
    // 変換の部品がある, パートを読み込んだ, 変換できる
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void 部品がありパートを読み込んでいれば変換できる(bool withConversion, bool loaded, bool expected)
    {
        SeparationFixture f = WithStems(withConversion);
        using StemSeparationViewModel vm = f.CreateViewModel();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        if (loaded)
        {
            vm.OpenResultCommand.Execute(null);
            Assert.Contains(nameof(vm.CanConvertToTracks), changed);
        }

        Assert.Equal(expected, vm.CanConvertToTracks);
        using StemToTracksViewModel? conversion = vm.CreateTrackConversion();
        Assert.Equal(expected, conversion is not null);
    }

    [Fact]
    public void 開いた画面には分離したパートと曲名が入る_設定は保存される()
    {
        SeparationFixture f = WithStems(true);
        using StemSeparationViewModel vm = f.CreateViewModel();
        vm.OpenResultCommand.Execute(null);
        using StemToTracksViewModel conversion = vm.CreateTrackConversion()!;

        Assert.Equal("曲名", conversion.SongName);
        Assert.Equal([StemKind.Drums, StemKind.Bass], conversion.Rows.Select(r => r.Kind));
        Assert.Equal(Path.Combine(Folder, "drums.wav"), conversion.Rows[0].Path);
        // 受け取り先（シーケンサー）がつながっていないので、選べる方法はない
        Assert.Empty(conversion.Rows[0].Options);

        conversion.Grid = GridOption.All[3];
        conversion.SaveChoices();
        var saved = Assert.IsType<StemSeparationSettings>(f.Settings.Sections[StemSeparationViewModel.SettingsSection]);
        Assert.Equal(0.125, saved.TrackGridBeats);
        Assert.Empty(saved.TrackConverters);
    }
}
