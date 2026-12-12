namespace MusicSoftware.ManualBuilder.Tests;

/// <summary>テスト用の一時フォルダ（終わったら消す）。</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "manual-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>ファイルを書く（フォルダも作る）。フルパスを返す。</summary>
    public string Write(string relative, string text)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /// <summary>PNG（頭の部分だけ）を書く。</summary>
    public string WritePng(string relative, int width, int height)
    {
        string full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, Png(width, height));
        return full;
    }

    /// <summary>幅と高さだけ正しい PNG の頭（署名＋IHDR）。</summary>
    public static byte[] Png(int width, int height)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(bytes, 0);
        bytes[16] = (byte)(width >> 24);
        bytes[17] = (byte)(width >> 16);
        bytes[18] = (byte)(width >> 8);
        bytes[19] = (byte)width;
        bytes[20] = (byte)(height >> 24);
        bytes[21] = (byte)(height >> 16);
        bytes[22] = (byte)(height >> 8);
        bytes[23] = (byte)height;
        return bytes;
    }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, true);
        }
    }
}

/// <summary>Chrome の代わり（呼ばれた引数を覚え、指定どおりに PDF を作る）。</summary>
internal sealed class FakeRunner : IProcessRunner
{
    /// <summary>返す終了コード</summary>
    public int ExitCode { get; set; }

    /// <summary>PDF に書く中身（null なら作らない）</summary>
    public string? PdfContent { get; set; } = "%PDF-1.7";

    /// <summary>プロファイルのフォルダを作るか（本物の Chrome は作る）</summary>
    public bool CreateProfile { get; set; } = true;

    public string? File { get; private set; }

    public IReadOnlyList<string> Arguments { get; private set; } = Array.Empty<string>();

    public string? ProfileDir { get; private set; }

    public int Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        File = fileName;
        Arguments = arguments;
        ProfileDir = arguments.First(a => a.StartsWith("--user-data-dir=", StringComparison.Ordinal))["--user-data-dir=".Length..];
        if (CreateProfile)
        {
            Directory.CreateDirectory(ProfileDir);
        }

        if (PdfContent is not null)
        {
            string pdf = arguments.First(a => a.StartsWith("--print-to-pdf=", StringComparison.Ordinal))["--print-to-pdf=".Length..];
            System.IO.File.WriteAllText(pdf, PdfContent);
        }

        return ExitCode;
    }
}
