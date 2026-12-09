using System.Text;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.Logging;
using Sentry;

namespace MusicSoftware.App.Diagnostics;

/// <summary>
/// 意見を Sentry のユーザーフィードバックとして送る（Sentry の準備は <see cref="CrashReporter"/> が行う）。
/// 不具合の自動送信の同意とは関係なく、利用者が送信ボタンを押したときだけ送る。
/// </summary>
public sealed class SentryFeedbackSender : IFeedbackSender
{
    /// <summary>送り終わるのを待つ時間</summary>
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(5);

    private readonly IAppLogger _logger;

    /// <summary>作成する。</summary>
    public SentryFeedbackSender(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public Task<bool> SendAsync(FeedbackRequest request) => Task.Run(() => Send(request));

    private bool Send(FeedbackRequest request)
    {
        try
        {
            // Sentry は送れなくても失敗を返さない（裏で送る）ため、ネットワークにつながっていないときは先に止める
            if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
            {
                _logger.Warn("ネットワークにつながっていないため、意見を送りませんでした");
                return false;
            }

            var hint = new SentryHint();
            if (request.Log is not null)
            {
                hint.AddAttachment(Encoding.UTF8.GetBytes(request.Log), "log.txt", AttachmentType.Default, "text/plain");
            }

            if (request.Screenshot is not null)
            {
                hint.AddAttachment(request.Screenshot, "screenshot.png", AttachmentType.Default, "image/png");
            }

            var feedback = new SentryFeedback(request.Message, request.Email, request.Name);
            SentrySdk.CaptureFeedback(
                feedback,
                out CaptureFeedbackResult result,
                scope => scope.SetTag("feedback_kind", FeedbackPolicy.KindTag(request.Kind)),
                hint);
            if (result != CaptureFeedbackResult.Success)
            {
                _logger.Warn($"意見を送れませんでした（{result}）");
                return false;
            }

            SentrySdk.Flush(FlushTimeout);
            _logger.Info("意見を送りました");
            return true;
        }
        catch (Exception ex)
        {
            _logger.Warn("意見の送信に失敗しました", ex);
            return false;
        }
    }
}
