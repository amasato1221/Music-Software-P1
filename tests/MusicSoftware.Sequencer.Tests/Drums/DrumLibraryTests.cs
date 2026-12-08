using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;

namespace MusicSoftware.Sequencer.Tests.Drums;

/// <summary>DrumLibrary のテスト。</summary>
public sealed class DrumLibraryTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeLogger _logger = new();

    public void Dispose() => _dir.Dispose();

    private DrumLibrary Lib(string? builtIn = null) => DrumTestUtil.Library(_dir, builtIn, _logger);

    private string UserFile(string name) => Path.Combine(_dir.Path, "user", name);

    [Fact]
    public void 作成_nullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => new DrumLibrary(null!, "u", _logger));
        Assert.Throws<ArgumentNullException>(() => new DrumLibrary("b", null!, _logger));
        Assert.Throws<ArgumentNullException>(() => new DrumLibrary("b", "u", null!));
        Assert.Equal(Path.Combine(_dir.Path, "user"), Lib().UserRoot);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("ドラム: スタンダード", true)]
    [InlineData("ドラム音: kick.wav", true)]
    [InlineData("ピアノ", false)]
    public void IsDrumPreset_頭の文字で判断(string? name, bool expected)
    {
        Assert.Equal(expected, DrumLibrary.IsDrumPreset(name));
    }

    [Fact]
    public void 音色名_内蔵キットは存在するフォルダだけ_取り込んだ音は名前順()
    {
        // 内蔵のフォルダに standard だけある場合
        string builtIn = Path.Combine(_dir.Path, "builtin");
        Directory.CreateDirectory(Path.Combine(builtIn, "standard"));
        DrumLibrary lib = Lib(builtIn);
        Assert.Equal(new[] { "ドラム: スタンダード" }, lib.PresetNames);

        Directory.CreateDirectory(Path.Combine(_dir.Path, "user"));
        DrumTestUtil.WriteWav(UserFile("b.wav"));
        DrumTestUtil.WriteWav(UserFile("a.wav"));
        File.WriteAllText(UserFile("memo.txt"), "x");
        Assert.Equal(new[] { "ドラム: スタンダード", "ドラム音: a.wav", "ドラム音: b.wav" }, lib.PresetNames);
        Assert.Equal("ドラム: スタンダード", DrumLibrary.DefaultKitPreset);
    }

    [Fact]
    public void 取り込んだ音の一覧_フォルダがなければ空()
    {
        Assert.Empty(Lib().ListUserSounds());
    }

    [Fact]
    public void Resolve_内蔵キットはGMの並びで鳴らし_ない音はnull()
    {
        DrumLibrary lib = Lib();
        Func<int, DrumSample?> map = lib.Resolve("ドラム: エレクトロ")!;
        Assert.NotNull(map(36));
        Assert.NotNull(map(35)); // 別名
        Assert.Null(map(60));
        Assert.Same(map(36), map(36)); // 読み込みを使い回す
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ドラム: ないキット")]
    [InlineData("ドラム音: ")]
    [InlineData("ピアノ")]
    public void Resolve_使えない音色名はnull(string? name)
    {
        Assert.Null(Lib().Resolve(name));
    }

    [Fact]
    public void Resolve_取り込んだ音はどのノートでも同じ音_ファイルがなければnull()
    {
        DrumLibrary lib = Lib();
        Func<int, DrumSample?> missing = lib.Resolve("ドラム音: none.wav")!;
        Assert.Null(missing(36));

        Directory.CreateDirectory(Path.Combine(_dir.Path, "user"));
        DrumTestUtil.WriteWav(UserFile("k.wav"));
        Func<int, DrumSample?> map = lib.Resolve("ドラム音: k.wav")!;
        Assert.NotNull(map(10));
        Assert.Same(map(10), map(90));
    }

    [Fact]
    public void Resolve_読めないファイルはnullで記録し_更新されたら読み直す()
    {
        DrumLibrary lib = Lib();
        Directory.CreateDirectory(Path.Combine(_dir.Path, "user"));
        File.WriteAllText(UserFile("bad.wav"), "not wav");
        Func<int, DrumSample?> map = lib.Resolve("ドラム音: bad.wav")!;
        Assert.Null(map(36));
        Assert.Null(map(36)); // 読めなかった結果も使い回す
        Assert.Single(_logger.Lines, l => l.Contains("bad.wav"));

        DrumTestUtil.WriteWav(UserFile("bad.wav"));
        File.SetLastWriteTimeUtc(UserFile("bad.wav"), DateTime.UtcNow.AddMinutes(1));
        Assert.NotNull(map(36));
    }

    [Fact]
    public void 取り込み_ファイルがない()
    {
        Assert.Null(Lib().Import(_dir.File("none.wav"), out string? error));
        Assert.Equal("ファイルが見つかりません。", error);
        Assert.Throws<ArgumentNullException>(() => Lib().Import(null!, out _));
    }

    [Fact]
    public void 取り込み_大きすぎる()
    {
        using (FileStream fs = File.Create(_dir.File("big.wav")))
        {
            fs.SetLength(DrumLibrary.MaxImportBytes + 1);
        }

        Assert.Null(Lib().Import(_dir.File("big.wav"), out string? error));
        Assert.Contains("大きすぎ", error);
    }

    [Fact]
    public void 取り込み_WAVでなければ失敗()
    {
        File.WriteAllText(_dir.File("x.wav"), "not wav");
        Assert.Null(Lib().Import(_dir.File("x.wav"), out string? error));
        Assert.Equal("WAV ファイルとして読めませんでした。", error);
        Assert.False(File.Exists(UserFile("x.wav")));
    }

    [Fact]
    public void 取り込み_写して音色名を返し_同じ中身は使い回し_違う中身は番号をつける()
    {
        DrumLibrary lib = Lib();
        string src = DrumTestUtil.WriteWav(_dir.File("kick.wav"), value: 0.5f);
        Assert.Equal("ドラム音: kick.wav", lib.Import(src, out string? error));
        Assert.Null(error);
        Assert.True(File.Exists(UserFile("kick.wav")));

        // 同じ中身をもう一度
        Assert.Equal("ドラム音: kick.wav", lib.Import(src, out _));

        // 同じ名前で違う中身
        string other = Path.Combine(_dir.Path, "other");
        Directory.CreateDirectory(other);
        string src2 = DrumTestUtil.WriteWav(Path.Combine(other, "kick.wav"), value: 0.1f);
        Assert.Equal("ドラム音: kick (2).wav", lib.Import(src2, out _));

        // 同じ大きさで違う中身（3つ目）
        string third = Path.Combine(_dir.Path, "third");
        Directory.CreateDirectory(third);
        string src3 = DrumTestUtil.WriteWav(Path.Combine(third, "kick.wav"), value: 0.2f);
        Assert.Equal("ドラム音: kick (3).wav", lib.Import(src3, out _));

        // 同じ名前で大きさが違う中身（4つ目）
        string fourth = Path.Combine(_dir.Path, "fourth");
        Directory.CreateDirectory(fourth);
        string src4 = DrumTestUtil.WriteWav(Path.Combine(fourth, "kick.wav"), frames: 10);
        Assert.Equal("ドラム音: kick (4).wav", lib.Import(src4, out _));

        // 保存先のファイルそのもの
        Assert.Equal("ドラム音: kick (2).wav", lib.Import(UserFile("kick (2).wav"), out _));
        Assert.Equal(4, lib.ListUserSounds().Count);
    }
}
