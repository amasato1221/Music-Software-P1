using System.Runtime.InteropServices;
using MusicSoftware.App.Services;
using MusicSoftware.Core.FileOpen;
using Velopack;

namespace MusicSoftware.App;

/// <summary>アプリの入口。</summary>
public static class Program
{
    /// <summary>先に起動しているアプリへファイルを渡すとき、相手が待ち受けを始めるまで待つ長さ</summary>
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 最初に Velopack の処理（インストール・更新・アンインストール時のフック）を実行し、
    /// その後に WPF アプリを起動する。Velopack が処理を終えた場合はここで終了することがある。
    /// インストール・更新のときは .msproj を関連付け、アンインストールのときは外す。
    /// すでにアプリが起動していれば、開くファイル（ダブルクリックした曲など）とモードの指定（--mode）をそちらへ渡して終了する。
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => FileAssociationRegistrar.Register())
            .OnAfterUpdateFastCallback(_ => FileAssociationRegistrar.Register())
            .OnBeforeUninstallFastCallback(_ => FileAssociationRegistrar.Unregister())
            .SetArgs(args)
            .Run();

        LaunchRequest request = LaunchArguments.Parse(args);
        string name = SingleInstanceChannel.NameFor(AppContext.BaseDirectory, Environment.UserName);
        SingleInstanceChannel? channel = SingleInstanceChannel.TryCreate(name);
        if (channel is null)
        {
            // 先のアプリが自分の画面を前に出せるようにしてから渡す（渡せなければ、このまま2つ目として起動する）
            AllowSetForegroundWindow(AsfwAny);
            if (SingleInstanceChannel.TrySendRequest(name, request, SendTimeout))
            {
                return;
            }
        }

        try
        {
            var app = new App { StartupRequest = request, SingleInstance = channel };
            app.InitializeComponent();
            app.Run();
        }
        finally
        {
            channel?.Dispose();
        }
    }

    /// <summary>どのプロセスにも前面に出ることを許す（ASFW_ANY）</summary>
    private const int AsfwAny = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
