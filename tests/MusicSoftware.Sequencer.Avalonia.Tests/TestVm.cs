using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Logging;
using MusicSoftware.Sequencer.Drums;
using MusicSoftware.Sequencer.Tests.Fakes;
using MusicSoftware.Sequencer.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Sequencer.Avalonia.Tests;

/// <summary>テスト用の ViewModel を作る。</summary>
public static class TestVm
{
    /// <summary>偽物の部品でシーケンサーの ViewModel を作る。</summary>
    public static SequencerViewModel Create() => new(new TestEnvironment().CreateContext());

    /// <summary>
    /// 取り込んだ音とサンプラーのキットがある ViewModel を作る。
    /// 取り込んだ音は一時フォルダの kick.wav、サンプラーのキットは「サンプラー: A (パッド)」。
    /// </summary>
    public static SequencerViewModel CreateWithSounds(string userRoot)
    {
        Directory.CreateDirectory(userRoot);
        File.WriteAllBytes(Path.Combine(userRoot, "kick.wav"), Array.Empty<byte>());
        ModeContext c = new TestEnvironment().CreateContext();
        var context = new ModeContext
        {
            Dispatcher = c.Dispatcher,
            Dialogs = c.Dialogs,
            Settings = c.Settings,
            Logger = c.Logger,
            Status = c.Status,
            Navigator = c.Navigator,
            AudioOutput = c.AudioOutput,
            AudioInput = c.AudioInput,
            MidiInput = c.MidiInput,
            SynthesizerFactory = new NamedFactory("サンプラー: A (パッド)", "サンプラー: A"),
            PlaylistSink = c.PlaylistSink,
        };
        return new SequencerViewModel(context, new DrumLibrary(Path.Combine(userRoot, "builtin"), userRoot, new FakeLogger()));
    }

    /// <summary>音色名の一覧を指定できる楽器の作成元</summary>
    private sealed class NamedFactory(params string[] names) : ISynthesizerFactory
    {
        public ISynthesizer Create(string? presetName = null) => new NamedSynth(names);

        private sealed class NamedSynth(string[] names) : ISynthesizer
        {
            public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

            public IReadOnlyList<string> PresetNames => names;

            public string PresetName => names[0];

            public void NoteOn(int note, float velocity)
            {
            }

            public void NoteOff(int note)
            {
            }

            public void AllNotesOff()
            {
            }

            public void SetPitchBend(float semitones)
            {
            }

            public void SetControl(int controller, float value)
            {
            }

            public void LoadPreset(string presetName)
            {
            }

            public int Read(Span<float> buffer)
            {
                buffer.Clear();
                return buffer.Length;
            }

            public void Dispose()
            {
            }
        }
    }
}
