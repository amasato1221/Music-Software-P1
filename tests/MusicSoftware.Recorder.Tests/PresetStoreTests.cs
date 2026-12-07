using System.Text.Json;
using MusicSoftware.Recorder.Effects;

namespace MusicSoftware.Recorder.Tests;

/// <summary>EffectPresetStore のテスト。</summary>
public class PresetStoreTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeFileSystem _files = new();

    public void Dispose() => _temp.Dispose();

    private EffectPresetStore Store() => new(_files, _temp.File("presets"));

    [Fact]
    public void 作成_引数がnull_例外()
    {
        Assert.Throws<ArgumentNullException>(() => new EffectPresetStore(null!, "x"));
        Assert.Throws<ArgumentNullException>(() => new EffectPresetStore(_files, null!));
    }

    [Theory]
    [InlineData(null, "プリセット名を入力してください。")]
    [InlineData("  ", "プリセット名を入力してください。")]
    [InlineData("a/b", "使えません")]
    [InlineData("a\tb", "使えません")]
    [InlineData("ボーカル用", null)]
    public void 名前の確認(string? name, string? expected)
    {
        string? error = EffectPresetStore.ValidateName(name);
        if (expected is null)
        {
            Assert.Null(error);
        }
        else
        {
            Assert.Contains(expected, error);
        }
    }

    [Fact]
    public void 一覧_フォルダがなければ空()
    {
        Assert.Empty(Store().List());
    }

    [Fact]
    public void 保存と読み込みと一覧と削除()
    {
        EffectPresetStore store = Store();
        Assert.Equal(_temp.File("presets"), store.Folder);
        var preset = new EffectPreset { Name = "ボーカル", Effects = { new EffectState { Type = "reverb", Values = { ["mix"] = 40 } } } };
        store.Save(preset);
        store.Save(new EffectPreset { Name = "ギター" });
        Assert.True(store.Exists("ボーカル"));
        Assert.Equal(new[] { "ギター", "ボーカル" }.Order(StringComparer.CurrentCulture), store.List());

        EffectPreset? loaded = store.Load("ボーカル");
        Assert.NotNull(loaded);
        Assert.Equal("ボーカル", loaded.Name);
        Assert.Equal(40, loaded.Effects[0].Values["mix"]);

        store.Delete("ボーカル");
        Assert.False(store.Exists("ボーカル"));
        store.Delete("ボーカル");   // ないものを消しても何もしない
        Assert.Equal(new[] { "ギター" }, store.List());
    }

    [Fact]
    public void 読み込み_ないものはnull_壊れているものはnull_nullのJSONもnull()
    {
        EffectPresetStore store = Store();
        Assert.Null(store.Load("なし"));
        Directory.CreateDirectory(store.Folder);
        File.WriteAllText(Path.Combine(store.Folder, "壊れ.json"), "{ これはJSONではない");
        Assert.Null(store.Load("壊れ"));
        File.WriteAllText(Path.Combine(store.Folder, "空.json"), "null");
        Assert.Null(store.Load("空"));
    }

    [Fact]
    public void 保存_名前が使えない_例外_nullも例外()
    {
        EffectPresetStore store = Store();
        Assert.Throws<ArgumentException>(() => store.Save(new EffectPreset { Name = "a:b" }));
        Assert.Throws<ArgumentNullException>(() => store.Save(null!));
    }

    [Fact]
    public void 保存されたJSONは読みやすい形()
    {
        EffectPresetStore store = Store();
        store.Save(new EffectPreset { Name = "x" });
        string json = File.ReadAllText(Path.Combine(store.Folder, "x.json"));
        Assert.Contains("\n", json);
        Assert.NotNull(JsonSerializer.Deserialize<EffectPreset>(json));
    }
}
