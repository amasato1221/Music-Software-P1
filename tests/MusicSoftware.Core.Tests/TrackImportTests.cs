using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests;

/// <summary>トラックの受け渡し（ITrackImportSink）の共通部品。</summary>
public sealed class TrackImportTests
{
    private sealed class Sink : ITrackImportSink
    {
        public List<TrackImportRequest> Requests { get; } = new();

        public bool CanImport(TrackImportKind kind) => kind == TrackImportKind.Notes;

        public TrackImportResult Import(TrackImportRequest request)
        {
            Requests.Add(request);
            return new TrackImportResult(1, 0, "ok");
        }
    }

    [Fact]
    public void トラックの種類()
    {
        Assert.Equal(TrackImportKind.Notes, new NoteTrackImport("a", null, false, []).Kind);
        Assert.Equal(TrackImportKind.Audio, new AudioTrackImport("a", "a.wav").Kind);
        Assert.Equal(0, new AudioTrackImport("a", "a.wav").StartBeat);
    }

    [Fact]
    public void 値として比べられる()
    {
        var note = new ImportedNote(1, 2, 60, 100);
        Assert.Equal(note, new ImportedNote(1, 2, 60, 100));
        Assert.NotEqual(note, note with { Note = 61 });
        (double start, double length, int number, int velocity) = note;
        Assert.Equal((1.0, 2.0, 60, 100), (start, length, number, velocity));

        ImportedNote[] notes = [note];
        var track = new NoteTrackImport("a", "p", true, notes);
        Assert.Equal(track, new NoteTrackImport("a", "p", true, notes));
        Assert.NotEqual(track, track with { IsDrum = false });
        Assert.Null(track.Volume);
        Assert.Equal(0.5, (track with { Volume = 0.5 }).Volume);
        Assert.Contains("a", track.ToString());

        var audio = new AudioTrackImport("b", "b.wav", 2);
        Assert.Equal(audio, new AudioTrackImport("b", "b.wav", 2));
        Assert.NotEqual(audio, audio with { StartBeat = 3 });
        Assert.Contains("b.wav", audio.ToString());
        Assert.NotEqual<ImportedTrack>(track, audio);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void 一つでも追加できれば成功(int added, bool succeeded) =>
        Assert.Equal(succeeded, new TrackImportResult(added, 0, string.Empty).Succeeded);

    [Fact]
    public void 中継は転送先がなければ受け取れない()
    {
        var proxy = new TrackImportSinkProxy();
        Assert.False(proxy.CanImport(TrackImportKind.Notes));
        var request = new TrackImportRequest("曲", 120, [new NoteTrackImport("a", null, false, []), new AudioTrackImport("b", "b.wav")]);
        TrackImportResult result = proxy.Import(request);
        Assert.Equal((0, 2, TrackImportSinkProxy.UnavailableMessage), (result.Added, result.Skipped, result.Message));
        Assert.Throws<ArgumentNullException>(() => proxy.Import(null!));
    }

    [Fact]
    public void 中継は転送先に渡す()
    {
        var sink = new Sink();
        var proxy = new TrackImportSinkProxy { Target = sink };
        Assert.Same(sink, proxy.Target);
        Assert.True(proxy.CanImport(TrackImportKind.Notes));
        Assert.False(proxy.CanImport(TrackImportKind.Audio));
        var request = new TrackImportRequest("曲", 120, []);
        Assert.Equal("ok", proxy.Import(request).Message);
        Assert.Same(request, sink.Requests.Single());
    }
}
