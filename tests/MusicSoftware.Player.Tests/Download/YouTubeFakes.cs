using MusicSoftware.Audio.Modes;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Tests.Fakes;

namespace MusicSoftware.Player.Tests.Download;

/// <summary>yt-dlp の代わり。呼ばれた内容を記録し、決めた出力と終了コードを返す。</summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    public List<ProcessRequest> Calls { get; } = new();

    /// <summary>exe ごとの版数（null なら --version が失敗する）</summary>
    public Dictionary<string, string?> Versions { get; } = new();

    public string[] UpdateLines { get; set; } = ["Latest version: stable@2025.12.01", "yt-dlp is up to date (stable@2025.12.01)"];
    public int UpdateExit { get; set; }
    public Exception? UpdateThrows { get; set; }

    public string[] DownloadLines { get; set; } = [];
    public int DownloadExit { get; set; }
    public Exception? DownloadThrows { get; set; }

    /// <summary>true ならダウンロードは中止されるまで終わらない</summary>
    public bool DownloadWaitsForCancel { get; set; }

    public TaskCompletionSource DownloadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IEnumerable<ProcessRequest> DownloadCalls => Calls.Where(c => c.Arguments.Contains("--no-playlist"));
    public IEnumerable<ProcessRequest> UpdateCalls => Calls.Where(c => c.Arguments.Contains("--update"));
    public IEnumerable<ProcessRequest> VersionCalls => Calls.Where(c => c.Arguments.SequenceEqual(["--version"]));

    public async Task<int> RunAsync(ProcessRequest request, Action<string> onOutput, CancellationToken cancellationToken)
    {
        Calls.Add(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Arguments.SequenceEqual(YtDlpCommand.Version()))
        {
            string? version = Versions.TryGetValue(request.FileName, out string? v) ? v : "2025.11.12";
            if (version is null)
            {
                return 1;
            }

            onOutput("");
            onOutput(version);
            onOutput("ignored");
            return 0;
        }

        if (request.Arguments.Contains("--update"))
        {
            if (UpdateThrows is not null)
            {
                throw UpdateThrows;
            }

            foreach (string line in UpdateLines)
            {
                onOutput(line);
            }

            if (UpdateExit == 0)
            {
                Versions[request.FileName] = "2025.12.01";
            }

            return UpdateExit;
        }

        DownloadStarted.TrySetResult();
        if (DownloadThrows is not null)
        {
            throw DownloadThrows;
        }

        foreach (string line in DownloadLines)
        {
            onOutput(line);
        }

        if (DownloadWaitsForCancel)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return DownloadExit;
    }
}

/// <summary>YouTube 取り込みのテストの道具一式。ファイルはメモリ上の集合で表す。</summary>
public sealed class YouTubeFixture
{
    public static readonly string AppFolder = Path.Combine(TestPaths.Root, "app");
    public static readonly string DataFolder = Path.Combine(TestPaths.Root, "data");
    public static readonly string DefaultFolder = Path.Combine(TestPaths.Root, "music", "ダウンロード");
    public const string VideoId = "dQw4w9WgXcQ";
    public const string VideoUrl = "https://www.youtube.com/watch?v=" + VideoId;

    public YouTubeFixture()
    {
        Files.UnionWith([Tools.BundledYtDlp, Tools.FfmpegExe, Tools.DenoPath]);
    }

    public PlayerFixture Player { get; } = new();
    public FakeProcessRunner Runner { get; } = new();
    public YouTubeToolPaths Tools { get; } = YouTubeToolPaths.FromFolders(AppFolder, DataFolder);
    public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
    public List<(string From, string To)> Copies { get; } = new();
    public Exception? CopyThrows { get; set; }
    public List<string> CreatedFolders { get; } = new();
    public Exception? CreateFolderThrows { get; set; }
    public Dictionary<string, string[]> FolderContents { get; } = new();
    public Exception? EnumerateThrows { get; set; }
    public List<string> Deleted { get; } = new();
    public HashSet<string> UndeletableFiles { get; } = new();
    public List<string> Opened { get; } = new();
    public List<IReadOnlyList<string>> AddedToPlaylist { get; } = new();

    public ModeContext Context => Player.Context;

    public YouTubeImportDependencies Deps => new()
    {
        Runner = Runner,
        Tools = Tools,
        DefaultSaveFolder = DefaultFolder,
        FileExists = Files.Contains,
        CopyFile = (from, to) =>
        {
            if (CopyThrows is not null)
            {
                throw CopyThrows;
            }

            Copies.Add((from, to));
            Files.Add(to);
        },
        CreateDirectory = path =>
        {
            if (CreateFolderThrows is not null)
            {
                throw CreateFolderThrows;
            }

            CreatedFolders.Add(path);
        },
        EnumerateFiles = folder => EnumerateThrows is not null ? throw EnumerateThrows
            : FolderContents.TryGetValue(folder, out string[]? files) ? files : [],
        DeleteFile = path =>
        {
            if (UndeletableFiles.Contains(path))
            {
                throw new IOException("使用中");
            }

            Deleted.Add(path);
        },
        OpenInExplorer = Opened.Add,
        Time = Player.Time,
    };

    public YtDlpService CreateService() => new(Deps, Player.Logger);

    public YouTubeImportViewModel CreateViewModel() => new(Context, Deps, AddedToPlaylist.Add);

    /// <summary>同意済み・更新確認済み（自動更新なし）の ViewModel</summary>
    public YouTubeImportViewModel CreateReady(string url = VideoUrl)
    {
        Player.Settings.Sections[YouTubeImportViewModel.SettingsSection] = new YouTubeImportSettings
        {
            ConsentAccepted = true,
            LastUpdateCheck = Player.Time.Now,
        };
        YouTubeImportViewModel vm = CreateViewModel();
        vm.Url = url;
        return vm;
    }

    public YouTubeImportSettings SavedSettings => (YouTubeImportSettings)Player.Settings.Sections[YouTubeImportViewModel.SettingsSection];
}
