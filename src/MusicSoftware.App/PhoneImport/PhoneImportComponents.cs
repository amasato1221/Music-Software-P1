using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;

namespace MusicSoftware.App.PhoneImport;

/// <summary>スマホからの取り込みに使う部品のまとめ。App が起動時に1つ作る。</summary>
public sealed class PhoneImportComponents : IDisposable
{
    private PhoneImportComponents(PhoneImportService service, PhoneImportCoordinator coordinator, string inboxFolder)
    {
        Service = service;
        Coordinator = coordinator;
        InboxFolder = inboxFolder;
    }

    /// <summary>受け付けの本体</summary>
    public PhoneImportService Service { get; }

    /// <summary>設定・画面の開閉との連携</summary>
    public PhoneImportCoordinator Coordinator { get; }

    /// <summary>受け取ったファイルを置くフォルダ（ミュージック\MusicSoftwareP1\スマホから）</summary>
    public string InboxFolder { get; }

    /// <summary>部品を組み立てる。</summary>
    public static PhoneImportComponents Create(
        Func<AppSettings> settings,
        Action save,
        IEnumerable<IModeModule> modules,
        IPlaylistSink playlist,
        IUiDispatcher dispatcher,
        IStatusReporter status,
        IAppLogger logger)
    {
        // 取り込み先になれるモード（録音・エフェクト、サンプラー）をつなぐ
        var targets = new Dictionary<PhoneImportDestination, IAudioImportTarget>();
        foreach (IModeModule module in modules)
        {
            if (module is IAudioImportTarget target && module.IsAvailable)
            {
                if (module.Id == ModeIds.Recorder)
                {
                    targets[PhoneImportDestination.Recorder] = target;
                }
                else if (module.Id == MusicSoftware.Sampler.SamplerMode.Id)
                {
                    targets[PhoneImportDestination.Sampler] = target;
                }
            }
        }

        var coordinator = new PhoneImportCoordinator(settings, save);
        var router = new PhoneImportRouter(() => coordinator.Destination, dispatcher, status, playlist, targets);
        string inbox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), App.DataFolderName, "スマホから");
        var receiver = new PhoneImportReceiver(inbox, new MediaFoundationConverter(), router.Deliver);
        var service = new PhoneImportService(() => coordinator.Key, receiver, logger, GetLocalAddresses, Environment.MachineName);
        coordinator.Service = service;
        return new PhoneImportComponents(service, coordinator, inbox);
    }

    /// <inheritdoc />
    public void Dispose() => Service.Dispose();

    /// <summary>この PC の IPv4 アドレス（つながっている有線・無線の LAN のみ）。</summary>
    private static IEnumerable<IPAddress> GetLocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                    && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return Array.Empty<IPAddress>();
        }
    }
}
