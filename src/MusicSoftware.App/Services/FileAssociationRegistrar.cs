using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MusicSoftware.Core.FileOpen;

namespace MusicSoftware.App.Services;

/// <summary>
/// .msproj をこのアプリに関連付ける・外す（Windows のレジストリの「現在のユーザー」に書く。管理者権限はいらない）。
/// 書く内容は <see cref="FileAssociationPlan"/>。インストール・更新・アンインストールのとき（Velopack のフック）に呼ぶ。
/// 失敗してもインストールは止めない（関連付けがないだけで、アプリは使える）。
/// </summary>
internal static class FileAssociationRegistrar
{
    /// <summary>関連付けが変わったことをエクスプローラーへ知らせる（SHCNE_ASSOCCHANGED）</summary>
    private const int ShcneAssocChanged = 0x08000000;

    /// <summary>SHCNF_IDLIST</summary>
    private const uint ShcnfIdList = 0;

    /// <summary>関連付ける。成功したら true。</summary>
    public static bool Register()
    {
        try
        {
            string current = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MusicSoftware.exe");
            string launcher = FileAssociationPlan.ResolveLauncher(AppContext.BaseDirectory, Path.GetFileName(current), current, File.Exists);
            using RegistryKey classes = Registry.CurrentUser.CreateSubKey(FileAssociationPlan.ClassesRoot);
            foreach (RegistryEntry entry in FileAssociationPlan.Create(launcher))
            {
                using RegistryKey key = classes.CreateSubKey(entry.SubKey);
                key.SetValue(entry.Name, entry.Value);
            }

            NotifyShell();
            return true;
        }
        catch (Exception ex) when (IsRegistryError(ex))
        {
            return false;
        }
    }

    /// <summary>関連付けを外す。ほかのアプリが .msproj の関連付けを取ったあとなら、このアプリの候補だけを外す。</summary>
    public static bool Unregister()
    {
        try
        {
            using RegistryKey? classes = Registry.CurrentUser.OpenSubKey(FileAssociationPlan.ClassesRoot, writable: true);
            if (classes is null)
            {
                return true;
            }

            classes.DeleteSubKeyTree(FileAssociationPlan.ProjectProgId, throwOnMissingSubKey: false);
            string? currentDefault;
            using (RegistryKey? ext = classes.OpenSubKey(FileKinds.ProjectExtension))
            {
                currentDefault = ext?.GetValue(string.Empty) as string;
            }

            if (FileAssociationPlan.ShouldDeleteExtensionKey(currentDefault))
            {
                classes.DeleteSubKeyTree(FileKinds.ProjectExtension, throwOnMissingSubKey: false);
            }
            else
            {
                using RegistryKey? openWith = classes.OpenSubKey(FileKinds.ProjectExtension + @"\OpenWithProgids", writable: true);
                openWith?.DeleteValue(FileAssociationPlan.ProjectProgId, throwOnMissingValue: false);
            }

            NotifyShell();
            return true;
        }
        catch (Exception ex) when (IsRegistryError(ex))
        {
            return false;
        }
    }

    private static bool IsRegistryError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException;

    private static void NotifyShell()
    {
        try
        {
            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // 知らせられなくても、次にエクスプローラーを開いたときに反映される
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
