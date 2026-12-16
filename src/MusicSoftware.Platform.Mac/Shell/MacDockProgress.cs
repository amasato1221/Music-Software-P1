using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Services;
using MusicSoftware.Platform.Mac.Native;

namespace MusicSoftware.Platform.Mac.Shell;

/// <summary>
/// Dock のアイコンに時間のかかる処理の進み具合（「45%」のバッジ）を出し、終わったらアイコンを1回跳ねさせる（Issue #181）。
/// Dock に棒の進み具合を描くには画面の部品を自前で描く必要があるため、バッジの文字で出す（できる範囲）。
/// 画面のスレッドから呼ぶ。アプリが手前にあるときの跳ねは macOS が出さない。
/// </summary>
public sealed class MacDockProgress : IAppIconProgress
{
    // NSInformationalRequest（1回だけ跳ねる。NSCriticalRequest は手前に来るまで跳ね続ける）
    private const long InformationalRequest = 10;

    private readonly IAppLogger _logger;
    private string _badge = string.Empty;

    /// <summary>作る。</summary>
    /// <param name="logger">失敗を残すログ</param>
    public MacDockProgress(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public void Show(TaskProgressSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        string badge = summary.BadgeText;
        if (badge == _badge)
        {
            return;
        }

        _badge = badge;
        Run("Dock の進み具合", app =>
        {
            IntPtr tile = ObjectiveC.Send(app, ObjectiveC.Selector("dockTile"));
            ObjectiveC.Send(tile, ObjectiveC.Selector("setBadgeLabel:"), badge.Length == 0 ? IntPtr.Zero : ObjectiveC.NSString(badge));
        });
    }

    /// <inheritdoc />
    public void RequestAttention() =>
        Run("Dock の知らせ", app => ObjectiveC.Send(app, ObjectiveC.Selector("requestUserAttention:"), (IntPtr)InformationalRequest));

    private void Run(string what, Action<IntPtr> action)
    {
        IntPtr pool = IntPtr.Zero;
        try
        {
            pool = ObjectiveC.AutoreleasePoolPush();
            IntPtr app = ObjectiveC.Send(ObjectiveC.GetClass("NSApplication"), ObjectiveC.Selector("sharedApplication"));
            if (app != IntPtr.Zero)
            {
                action(app);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Mac 以外（テスト）では何もしない。表示だけの機能なので止めない
            _logger.Warn($"{what}を出せませんでした", ex);
        }
        finally
        {
            if (pool != IntPtr.Zero)
            {
                ObjectiveC.AutoreleasePoolPop(pool);
            }
        }
    }
}
