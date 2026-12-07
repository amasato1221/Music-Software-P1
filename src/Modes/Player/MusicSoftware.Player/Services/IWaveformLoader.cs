namespace MusicSoftware.Player.Services;

/// <summary>曲全体の波形（区間ごとの最大振幅）を作る。</summary>
public interface IWaveformLoader
{
    /// <summary>波形を作る（裏のスレッドで呼ばれる）。</summary>
    /// <param name="path">ファイル</param>
    /// <param name="points">区間の数</param>
    /// <param name="cancellationToken">中断</param>
    float[] Load(string path, int points, CancellationToken cancellationToken);
}
