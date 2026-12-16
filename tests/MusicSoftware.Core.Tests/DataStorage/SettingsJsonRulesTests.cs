using System.Text.Json.Nodes;
using MusicSoftware.Core.DataStorage;

namespace MusicSoftware.Core.Tests.DataStorage;

public class SettingsJsonRulesTests
{
    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static readonly System.Text.Json.JsonSerializerOptions Raw = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string Json(JsonNode node) => node.ToJsonString(Raw);

    [Fact]
    public void 初期化_残す項目とYouTubeの同意だけ残る()
    {
        JsonObject current = Parse("""
            {"app":{"sendCrashReports":true,"welcomeShown":true,"lastSeenVersion":"0.14.0","seenWhatsNewTourIds":["a"],
                    "updateChannel":"Preview","phoneImportKey":"k","bufferMs":80,"keyBindings":{"x":"Ctrl+Q"}},
             "player.youtube":{"consentAccepted":true,"saveFolder":"C:\\m"},
             "sequencer":{"bpm":140}}
            """);

        JsonObject reset = SettingsJsonRules.Reset(current);

        Assert.Equal(
            """{"app":{"sendCrashReports":true,"welcomeShown":true,"lastSeenVersion":"0.14.0","seenWhatsNewTourIds":["a"],"updateChannel":"Preview","phoneImportKey":"k"},"player.youtube":{"consentAccepted":true}}""",
            Json(reset));
        Assert.Equal(80, current["app"]!["bufferMs"]!.GetValue<int>()); // 元は変えない
    }

    [Theory]
    [InlineData("{}", "{}")]
    [InlineData("""{"app":{"bufferMs":80}}""", "{}")]
    [InlineData("""{"app":"壊れた値","player.youtube":{"saveFolder":"x"}}""", "{}")]
    [InlineData("""{"player.youtube":"壊れた値"}""", "{}")]
    public void 初期化_残すものがなければ空(string json, string expected)
    {
        Assert.Equal(expected, Json(SettingsJsonRules.Reset(Parse(json))));
    }

    [Fact]
    public void 持ち出し_PCごとの項目_Mac版の配置_場所を除く()
    {
        JsonObject current = Parse("""
            {"app":{"window":{"left":1},"dockLayout":"<x/>","dockLayoutVersion":2,"outputDeviceId":"d","outputMode":"Asio",
                    "asioDriverName":"a","midiInputDevice":"m","recentFiles":[],"phoneImportKey":"k","bufferMs":80,"lastModeId":"player"},
             "app.avaloniaDock":{"layout":"x"},
             "player.stems":{"saveFolder":"C:\\Users\\u\\Music","layout":"Four"},
             "browser":{"folders":["/Users/u/loops","相対/は残す"],"items":[{"name":"a","path":"\\\\srv\\share"},{"name":"b"}]},
             "recorder":{"inputs":[["~/x"]]}}
            """);

        JsonObject export = SettingsJsonRules.ForExport(current);

        Assert.Equal(
            """{"app":{"bufferMs":80,"lastModeId":"player"},"player.stems":{"layout":"Four"},"browser":{"folders":["相対/は残す"],"items":[{"name":"b"}]},"recorder":{"inputs":[[]]}}""",
            Json(export));
        Assert.True(current.ContainsKey("app.avaloniaDock")); // 元は変えない
    }

    [Fact]
    public void 持ち出し_アプリ全体の区画がない_壊れていても他は除く()
    {
        Assert.Equal("""{"x":{"n":1}}""", Json(SettingsJsonRules.ForExport(Parse("""{"x":{"n":1,"p":"/a"}}"""))));
        Assert.Equal("""{"app":3}""", Json(SettingsJsonRules.ForExport(Parse("""{"app":3}"""))));
    }

    [Theory]
    [InlineData(@"C:\Users", true)]
    [InlineData("c:/music", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData("/Users/u", true)]
    [InlineData("~/Music", true)]
    [InlineData("Music/録音", false)]
    [InlineData("Ctrl+Z", false)]
    [InlineData("C:", false)]
    [InlineData("~x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void 場所に見えるか(string? text, bool expected)
    {
        Assert.Equal(expected, SettingsJsonRules.LooksLikePath(text));
    }

    [Fact]
    public void 読み込み_PCごとの項目と一度答えたことは今の値_読み込んだ側の場所は捨てる()
    {
        JsonObject current = Parse("""
            {"app":{"window":{"left":5},"outputDeviceId":"今の","sendCrashReports":false,"welcomeShown":true,"bufferMs":50},
             "app.avaloniaDock":{"layout":"今"},
             "player.stems":{"saveFolder":"D:\\今の分離","layout":"Six"},
             "recorder":{"folder":"/Users/今/録音","nested":{"deep":"/今/深い","n":1}},
             "synth":{"folder":"/今/音色"},
             "sampler":"壊れた値",
             "other":{"name":"x"}}
            """);
        JsonObject imported = Parse("""
            {"app":{"window":{"left":9},"outputDeviceId":"前の","sendCrashReports":true,"bufferMs":120,"phoneImportKey":"前"},
             "app.avaloniaDock":{"layout":"前"},
             "player.stems":{"saveFolder":"C:\\前の分離","layout":"Four"},
             "recorder":"壊れた値",
             "sampler":{"kit":"a"},
             "keys":{"a":1}}
            """);

        JsonObject merged = SettingsJsonRules.MergeImported(current, imported);

        Assert.Equal(
            """{"app":{"bufferMs":120,"window":{"left":5},"outputDeviceId":"今の","sendCrashReports":false,"welcomeShown":true},"player.stems":{"layout":"Four","saveFolder":"D:\\今の分離"},"recorder":"壊れた値","sampler":{"kit":"a"},"keys":{"a":1},"app.avaloniaDock":{"layout":"今"},"synth":{"folder":"/今/音色"}}""",
            Json(merged));
    }

    [Fact]
    public void 読み込み_今の設定が空なら読み込んだ側から場所とPCごとの項目を除くだけ()
    {
        JsonObject merged = SettingsJsonRules.MergeImported(new JsonObject(), Parse("""{"app":{"window":{},"bufferMs":80},"x":{"p":"/a"}}"""));

        Assert.Equal("""{"app":{"bufferMs":80},"x":{}}""", Json(merged));
    }

    [Fact]
    public void 読み込み_読み込んだ側にアプリ全体の区画がなければ今の値で作る_今の値もなければ作らない()
    {
        Assert.Equal(
            """{"app":{"outputDeviceId":"d"}}""",
            Json(SettingsJsonRules.MergeImported(Parse("""{"app":{"outputDeviceId":"d","bufferMs":1}}"""), new JsonObject())));
        Assert.Equal("{}", Json(SettingsJsonRules.MergeImported(Parse("""{"app":{"bufferMs":1}}"""), new JsonObject())));
    }

    [Fact]
    public void 読み込み_場所でない同じ名前の項目が読み込んだ側にあれば今の場所で上書きしない()
    {
        JsonObject merged = SettingsJsonRules.MergeImported(Parse("""{"x":{"folder":"/今"}}"""), Parse("""{"x":{"folder":"相対"}}"""));

        Assert.Equal("""{"x":{"folder":"相対"}}""", Json(merged));
    }

    [Fact]
    public void 引数なし_例外()
    {
        Assert.Throws<ArgumentNullException>(() => SettingsJsonRules.Reset(null!));
        Assert.Throws<ArgumentNullException>(() => SettingsJsonRules.ForExport(null!));
        Assert.Throws<ArgumentNullException>(() => SettingsJsonRules.MergeImported(null!, new JsonObject()));
        Assert.Throws<ArgumentNullException>(() => SettingsJsonRules.MergeImported(new JsonObject(), null!));
    }
}
