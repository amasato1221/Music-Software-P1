using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace MusicSoftware.ManualBuilder;

/// <summary>写真の中の部品の位置（写真の左上からの px）。</summary>
public sealed record TargetBounds(double X, double Y, double Width, double Height);

/// <summary>画面写真 1 枚（PNG と、部品の位置）。</summary>
public sealed record ScreenShot(string Name, byte[] Png, int Width, int Height, IReadOnlyDictionary<string, TargetBounds> Targets);

/// <summary>写真に付ける番号 1 つ（<c>番号 目印 説明</c> の 1 行）。</summary>
public sealed record ScreenMark(int Number, string TargetId, string Text);

/// <summary>
/// 画面写真を読む。写真のフォルダに「名前.png」と「名前.json」がある（テストが撮る。docs/02_詳細設計書.md 2.23）。
/// json は <c>{"width":1400,"height":880,"targets":{"player.add":{"x":..,"y":..,"width":..,"height":..}}}</c>。
/// json がなければ番号の枠は描けない（写真だけ載せる）。
/// </summary>
public sealed class ShotStore
{
    private readonly string _dir;

    /// <summary>写真のフォルダを指定して作る。</summary>
    public ShotStore(string dir) => _dir = dir ?? throw new ArgumentNullException(nameof(dir));

    /// <summary>写真を読む。PNG がなければ <see cref="ManualException"/>。</summary>
    public ScreenShot Load(string name)
    {
        string png = Path.Combine(_dir, name + ".png");
        if (!File.Exists(png))
        {
            throw new ManualException($"画面写真がありません：{png}（画面写真のテストを先に実行してください）");
        }

        byte[] bytes = File.ReadAllBytes(png);
        (int width, int height) = PngSize(bytes);
        string json = Path.Combine(_dir, name + ".json");
        var targets = File.Exists(json) ? ReadTargets(File.ReadAllText(json), json) : new Dictionary<string, TargetBounds>();
        return new ScreenShot(name, bytes, width, height, targets);
    }

    /// <summary>PNG の幅と高さ（IHDR）を読む。PNG でなければ <see cref="ManualException"/>。</summary>
    public static (int Width, int Height) PngSize(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(signature))
        {
            throw new ManualException("画面写真が PNG ではありません。");
        }

        int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        if (width <= 0 || height <= 0)
        {
            throw new ManualException("画面写真の大きさが正しくありません。");
        }

        return (width, height);
    }

    /// <summary>部品の位置の json を読む。形が違えば <see cref="ManualException"/>。</summary>
    public static Dictionary<string, TargetBounds> ReadTargets(string json, string source)
    {
        var result = new Dictionary<string, TargetBounds>(StringComparer.Ordinal);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("targets", out JsonElement targets))
            {
                foreach (JsonProperty p in targets.EnumerateObject())
                {
                    JsonElement b = p.Value;
                    result[p.Name] = new TargetBounds(
                        b.GetProperty("x").GetDouble(), b.GetProperty("y").GetDouble(), b.GetProperty("width").GetDouble(), b.GetProperty("height").GetDouble());
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ManualException($"部品の位置のファイルを読めません：{source}（{ex.Message}）");
        }

        return result;
    }
}

/// <summary>
/// 原稿の <c>::: screen 名前 見出し</c> ～ <c>:::</c> を、番号の枠付きの写真（HTML の figure）にする。
/// 中の行は <c>番号 目印 説明</c>（例 <c>1 player.add 曲を追加する</c>）。目印が写真にないときは枠を描かず、警告を返す。
/// </summary>
public static class ScreenFigure
{
    /// <summary>指定の 1 行目を読む（名前と見出し）。</summary>
    public static (string Name, string Caption) ParseHeader(string line, string source)
    {
        string rest = line.Trim()["::: screen".Length..].Trim();
        if (rest.Length == 0)
        {
            throw new ManualException($"{source}：::: screen の後に写真の名前がありません。");
        }

        int space = rest.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? (rest, string.Empty) : (rest[..space], rest[(space + 1)..].Trim());
    }

    /// <summary>番号の行を読む。形が違えば <see cref="ManualException"/>。</summary>
    public static ScreenMark ParseMark(string line, string source)
    {
        string[] parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1)
        {
            throw new ManualException($"{source}：写真の番号の行は「番号 目印 説明」の形にしてください：{line.Trim()}");
        }

        return new ScreenMark(number, parts[1], parts[2].Trim());
    }

    /// <summary>figure の HTML を作る。描けなかった番号は <paramref name="warnings"/> に足す。</summary>
    public static string Render(ScreenShot shot, string caption, IReadOnlyList<ScreenMark> marks, ICollection<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(shot);
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(warnings);
        var html = new StringBuilder();
        html.Append("<figure class=\"shot\">");
        html.Append(CultureInfo.InvariantCulture, $"<div class=\"shot-frame\" style=\"aspect-ratio:{shot.Width}/{shot.Height}\">");
        html.Append("<img alt=\"").Append(WebUtility.HtmlEncode(caption.Length > 0 ? caption : shot.Name)).Append("\" src=\"data:image/png;base64,")
            .Append(Convert.ToBase64String(shot.Png)).Append("\" />");
        foreach (ScreenMark mark in marks)
        {
            if (!shot.Targets.TryGetValue(mark.TargetId, out TargetBounds? b))
            {
                warnings.Add($"写真「{shot.Name}」に部品「{mark.TargetId}」が写っていないため、番号 {mark.Number} の枠を描けませんでした。");
                continue;
            }

            html.Append(CultureInfo.InvariantCulture,
                $"<span class=\"mark-box\" style=\"left:{Pct(b.X, shot.Width)}%;top:{Pct(b.Y, shot.Height)}%;width:{Pct(b.Width, shot.Width)}%;height:{Pct(b.Height, shot.Height)}%\"></span>");
            html.Append(CultureInfo.InvariantCulture,
                $"<span class=\"mark-num\" style=\"left:{Pct(b.X, shot.Width)}%;top:{Pct(b.Y, shot.Height)}%\">{mark.Number}</span>");
        }

        html.Append("</div>");
        if (caption.Length > 0)
        {
            html.Append("<figcaption>").Append(WebUtility.HtmlEncode(caption)).Append("</figcaption>");
        }

        if (marks.Count > 0)
        {
            html.Append("<ol class=\"legend\">");
            foreach (ScreenMark mark in marks)
            {
                html.Append(CultureInfo.InvariantCulture, $"<li><span class=\"num\">{mark.Number}</span>")
                    .Append(WebUtility.HtmlEncode(mark.Text)).Append("</li>");
            }

            html.Append("</ol>");
        }

        html.Append("</figure>");
        return html.ToString();
    }

    /// <summary>写真の大きさに対する割合（%、小数 2 桁。0～100 に収める）。</summary>
    public static string Pct(double value, int size) =>
        Math.Clamp(value / size * 100, 0, 100).ToString("0.##", CultureInfo.InvariantCulture);
}
