using System.ComponentModel;
using MusicSoftware.Core.Help;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Tests.Fakes;
using MusicSoftware.Core.Update;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests;

/// <summary>説明書（PDF）を開く（docs/tests/説明書_テスト仕様書.md 3 章）。</summary>
public class UserManualTests
{
    private static readonly string AppDir = Path.Combine("app", "dir");

    private static readonly string Pdf = Path.Combine("app", "dir", "Manual", "UserManual.pdf");

    [Fact]
    public void 置き場所はアプリのフォルダのManual() => Assert.Equal(Pdf, UserManual.PathIn(AppDir));

    [Fact]
    public void あれば開く_案内は出さない()
    {
        var opened = new List<string>();
        var messages = new List<string>();
        UserManualOpenResult result = UserManual.Open(AppDir, p => p == Pdf, opened.Add, (_, m) => messages.Add(m));
        Assert.Equal(UserManualOpenResult.Opened, result);
        Assert.Equal(new[] { Pdf }, opened);
        Assert.Empty(messages);
    }

    [Fact]
    public void なければリリースのページを案内する_開かない()
    {
        var opened = new List<string>();
        (string Title, string Text)? message = null;
        UserManualOpenResult result = UserManual.Open(AppDir, _ => false, opened.Add, (t, m) => message = (t, m));
        Assert.Equal(UserManualOpenResult.NotFound, result);
        Assert.Empty(opened);
        Assert.Equal(("説明書", UserManual.NotFoundMessage), message);
        Assert.Contains("https://github.com/amasato1221/Music-Software-P1/releases/latest", UserManual.NotFoundMessage, StringComparison.Ordinal);
    }

    public static TheoryData<Exception> OpenErrors() => new()
    {
        new Win32Exception(2),                 // 関連付けがない（Windows）
        new InvalidOperationException("x"),
        new IOException("x"),
        new PlatformNotSupportedException("x"),
    };

    [Theory]
    [MemberData(nameof(OpenErrors))]
    public void 開けなければ場所を添えて案内する(Exception error)
    {
        (string Title, string Text)? message = null;
        UserManualOpenResult result = UserManual.Open(AppDir, _ => true, _ => throw error, (t, m) => message = (t, m));
        Assert.Equal(UserManualOpenResult.Failed, result);
        Assert.Equal(("説明書", UserManual.FailedMessage(Pdf)), message);
        Assert.EndsWith("場所：" + Pdf, UserManual.FailedMessage(Pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void 想定外の例外はそのまま() =>
        Assert.Throws<ArgumentException>(() => UserManual.Open(AppDir, _ => true, _ => throw new ArgumentException("x"), (_, _) => { }));

    [Fact]
    public void 引数がnullは例外()
    {
        Assert.Throws<ArgumentNullException>(() => UserManual.PathIn(null!));
        Assert.Throws<ArgumentNullException>(() => UserManual.Open(AppDir, null!, _ => { }, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => UserManual.Open(AppDir, _ => true, null!, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => UserManual.Open(AppDir, _ => true, _ => { }, null!));
        Assert.Throws<ArgumentNullException>(() => UserManual.Open(null!, _ => true, _ => { }, (_, _) => { }));
    }

    [Fact]
    public void ヘルプの説明書コマンド_要求イベントが出る_購読者なしでも例外にならない()
    {
        var shell = new ShellViewModel(new IModeModule[] { new FakeMode(ModeIds.Player, 10) }, new MemorySettingsStore(),
            new UpdateCoordinator(new FakeUpdateClient()), new ImmediateDispatcher(), new RecordingLogger(), "1.0.0");
        shell.Initialize();
        shell.OpenManualCommand.Execute(null);
        int count = 0;
        shell.ManualRequested += (_, _) => count++;
        shell.OpenManualCommand.Execute(null);
        Assert.Equal(1, count);
    }
}
