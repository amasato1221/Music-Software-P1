using Velopack;

namespace MusicSoftware.App;

/// <summary>アプリの入口。</summary>
public static class Program
{
    /// <summary>
    /// 最初に Velopack の処理（インストール・更新・アンインストール時のフック）を実行し、
    /// その後に WPF アプリを起動する。Velopack が処理を終えた場合はここで終了することがある。
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().SetArgs(args).Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
