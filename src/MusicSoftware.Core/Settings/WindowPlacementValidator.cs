namespace MusicSoftware.Core.Settings;

/// <summary>
/// 保存されたウィンドウの位置が画面の外になっていないかを確認し、必要なら直す。
/// （モニターを外した後などに、ウィンドウが見えなくなるのを防ぐ）
/// </summary>
public static class WindowPlacementValidator
{
    /// <summary>最小の幅</summary>
    public const double MinWidth = 800;

    /// <summary>最小の高さ</summary>
    public const double MinHeight = 600;

    /// <summary>
    /// 位置と大きさを、画面全体（仮想スクリーン）の範囲に収める。保存値がない場合は null。
    /// </summary>
    /// <param name="saved">保存されていた値</param>
    /// <param name="screenLeft">画面全体の左端</param>
    /// <param name="screenTop">画面全体の上端</param>
    /// <param name="screenWidth">画面全体の幅</param>
    /// <param name="screenHeight">画面全体の高さ</param>
    public static WindowPlacement? Validate(WindowPlacement? saved, double screenLeft, double screenTop, double screenWidth, double screenHeight)
    {
        if (saved is null || double.IsNaN(saved.Width) || double.IsNaN(saved.Height) || screenWidth <= 0 || screenHeight <= 0)
        {
            return null;
        }

        double width = Math.Clamp(saved.Width, Math.Min(MinWidth, screenWidth), screenWidth);
        double height = Math.Clamp(saved.Height, Math.Min(MinHeight, screenHeight), screenHeight);
        double left = Math.Clamp(saved.Left, screenLeft, screenLeft + screenWidth - width);
        double top = Math.Clamp(saved.Top, screenTop, screenTop + screenHeight - height);

        return new WindowPlacement { Left = left, Top = top, Width = width, Height = height, Maximized = saved.Maximized };
    }
}
