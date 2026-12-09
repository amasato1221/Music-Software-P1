namespace MusicSoftware.Platform.Mac.Tests;

/// <summary>macOS でだけ動かすテスト（Mac の機能を実際に使うもの）。ほかの OS では「対象外」として飛ばす。</summary>
public sealed class MacFactAttribute : FactAttribute
{
    /// <summary>作成する。</summary>
    public MacFactAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "macOS でだけ動かすテスト";
        }
    }
}
