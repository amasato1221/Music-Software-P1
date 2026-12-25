using System.Reflection;
using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Analysis;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Separation;

namespace MusicSoftware.Audio.Tests;

/// <summary>
/// DJ1 と共用する部品（パート分離・テンポ検出）が、モード（Player / AudioEdit）や画面（WPF / Avalonia）に
/// 依存していないことの検査（DJ1 基本設計書 5.4 の R-01・R-02）。
/// 画面やモードの部品を参照すると、DJ1 からこの部品だけを使えなくなるため、参照が増えたらここで止める。
/// </summary>
public class SharedComponentBoundaryTests
{
    /// <summary>共有部品から参照してはいけないアセンブリ名の頭</summary>
    private static readonly string[] Forbidden =
    {
        "MusicSoftware.Player",
        "MusicSoftware.AudioEdit",
        "MusicSoftware.Recorder",
        "MusicSoftware.Sampler",
        "MusicSoftware.Sequencer",
        "MusicSoftware.Synth",
        "MusicSoftware.Browser",
        "MusicSoftware.App",
        "MusicSoftware.Shared",
        "MusicSoftware.Platform",
        "Avalonia",
        "PresentationCore",
        "PresentationFramework",
        "WindowsBase",
        "System.Windows",
    };

    /// <summary>共有部品から参照してよい P1 のアセンブリ</summary>
    private static readonly HashSet<string> AllowedOwn = new(StringComparer.Ordinal)
    {
        "MusicSoftware.Core",
        "MusicSoftware.Audio",
    };

    public static TheoryData<string> SharedAssemblies => new()
    {
        "MusicSoftware.Audio",
        "MusicSoftware.Audio.Separation",
    };

    private static Assembly Load(string name) => name switch
    {
        "MusicSoftware.Audio" => typeof(TempoDetector).Assembly,
        _ => typeof(StemSeparationService).Assembly,
    };

    [Theory]
    [MemberData(nameof(SharedAssemblies))]
    public void 共有部品_モードと画面を参照しない(string assemblyName)
    {
        Assembly assembly = Load(assemblyName);
        Assert.Equal(assemblyName, assembly.GetName().Name);

        foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
        {
            string name = reference.Name!;
            Assert.DoesNotContain(Forbidden, f => name == f || name.StartsWith(f + ".", StringComparison.Ordinal));
            if (name.StartsWith("MusicSoftware.", StringComparison.Ordinal))
            {
                Assert.Contains(name, AllowedOwn);
            }
        }
    }

    [Fact]
    public void パート分離_共有の音声部品とONNXRuntimeを使う()
    {
        string[] names = typeof(StemSeparationService).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

        Assert.Contains("MusicSoftware.Audio", names);
        Assert.Contains("Microsoft.ML.OnnxRuntime", names);
    }

    [Theory]
    [InlineData(typeof(TempoDetector), "MusicSoftware.Audio", "MusicSoftware.Audio.Analysis")]
    [InlineData(typeof(TempoEstimate), "MusicSoftware.Audio", "MusicSoftware.Audio.Analysis")]
    [InlineData(typeof(OnsetEnvelope), "MusicSoftware.Audio", "MusicSoftware.Audio.Analysis")]
    [InlineData(typeof(IAudioDecoder), "MusicSoftware.Audio", "MusicSoftware.Audio.Abstractions")]
    [InlineData(typeof(FirstTwoChannelsSampleProvider), "MusicSoftware.Audio", "MusicSoftware.Audio.Dsp")]
    [InlineData(typeof(StemSeparationService), "MusicSoftware.Audio.Separation", "MusicSoftware.Audio.Separation")]
    [InlineData(typeof(StemSeparationDependencies), "MusicSoftware.Audio.Separation", "MusicSoftware.Audio.Separation")]
    [InlineData(typeof(StemModelDownloader), "MusicSoftware.Audio.Separation", "MusicSoftware.Audio.Separation")]
    [InlineData(typeof(OnnxStemModel), "MusicSoftware.Audio.Separation", "MusicSoftware.Audio.Separation")]
    [InlineData(typeof(VcRuntimeCheck), "MusicSoftware.Audio.Separation", "MusicSoftware.Audio.Separation")]
    public void 共有する部品_置き場所(Type type, string assembly, string ns)
    {
        Assert.True(type.IsPublic);
        Assert.Equal(assembly, type.Assembly.GetName().Name);
        Assert.Equal(ns, type.Namespace);
    }
}
