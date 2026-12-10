using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Player.Separation.Slicing;

/// <summary>
/// 切り出しの候補1つ（一覧の1行）。開始・終了は <see cref="SampleSlicerViewModel"/> が範囲を確かめてから変える。
/// </summary>
public sealed class SliceCandidateViewModel : ObservableObject
{
    private readonly Func<SliceCandidateViewModel, bool, bool> _canCheck;
    private bool _isChecked;
    private double _startSeconds;
    private double _endSeconds;

    /// <summary>作成する。</summary>
    /// <param name="number">番号（1 から。ファイル名にも使う）</param>
    /// <param name="candidate">見つけた候補</param>
    /// <param name="canCheck">チェックを付けて（外して）よいか（パッドの数を超えるときは false）</param>
    public SliceCandidateViewModel(int number, SliceCandidate candidate, Func<SliceCandidateViewModel, bool, bool> canCheck)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        _canCheck = canCheck ?? throw new ArgumentNullException(nameof(canCheck));
        Number = number;
        Candidate = candidate;
        _startSeconds = candidate.StartSeconds;
        _endSeconds = candidate.EndSeconds;
    }

    /// <summary>番号（1 から）</summary>
    public int Number { get; }

    /// <summary>見つけたときの候補</summary>
    public SliceCandidate Candidate { get; }

    /// <summary>種類の名前</summary>
    public string Label => Candidate.Label;

    /// <summary>開始（秒）</summary>
    public double StartSeconds
    {
        get => _startSeconds;
        internal set
        {
            if (SetProperty(ref _startSeconds, value))
            {
                OnPropertyChanged(nameof(LengthSeconds));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>終了（秒）</summary>
    public double EndSeconds
    {
        get => _endSeconds;
        internal set
        {
            if (SetProperty(ref _endSeconds, value))
            {
                OnPropertyChanged(nameof(LengthSeconds));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>長さ（秒）</summary>
    public double LengthSeconds => _endSeconds - _startSeconds;

    /// <summary>一覧に出す説明（例：「03 キック　12.345 秒から 0.250 秒」）</summary>
    public string Summary => $"{Number:00} {Label}　{StartSeconds:0.000} 秒から {LengthSeconds:0.000} 秒";

    /// <summary>サンプラーへ送る（保存する）ものとして選んだか</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (value != _isChecked && _canCheck(this, value))
            {
                _isChecked = value;
                OnPropertyChanged();
            }
            else
            {
                // 付けられなかったときもチェックボックスを元の状態に戻す
                OnPropertyChanged();
            }
        }
    }
}
