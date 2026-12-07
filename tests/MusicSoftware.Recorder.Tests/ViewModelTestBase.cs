using MusicSoftware.Recorder.ViewModels;

namespace MusicSoftware.Recorder.Tests;

/// <summary>RecorderViewModel のテストの共通部分。</summary>
public abstract class ViewModelTestBase : IDisposable
{
    protected TestEnvironment Env { get; } = new();

    public void Dispose()
    {
        Env.Dispose();
        GC.SuppressFinalize(this);
    }

    protected RecorderViewModel Create() => new(Env.Context, Env.Platform);

    /// <summary>条件が満たされるまで待つ（裏のスレッドを待つテスト用）。</summary>
    protected static async Task WaitUntil(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > limit)
            {
                throw new TimeoutException("条件が満たされませんでした。");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>録音フォルダに WAV を作る。</summary>
    protected string MakeWav(string name, int frames = 4800, DateTime? time = null)
    {
        Directory.CreateDirectory(Env.RecordingFolder);
        string path = Path.Combine(Env.RecordingFolder, name);
        TestAudio.WriteWav(path, TestAudio.Sine(440, 48000, frames, 2), 48000, 2);
        if (time is not null)
        {
            File.SetLastWriteTime(path, time.Value);
        }

        return path;
    }

    /// <summary>録音一覧から名前で選ぶ。</summary>
    protected static void Select(RecorderViewModel vm, string fileName) =>
        vm.SelectedRecording = vm.Recordings.Single(r => r.FileName == fileName);
}
