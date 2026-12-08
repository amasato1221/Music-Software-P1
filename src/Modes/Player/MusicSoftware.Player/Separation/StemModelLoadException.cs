namespace MusicSoftware.Player.Separation;

/// <summary>取得済みのモデルを開けなかった（壊れている・形が違う）。取得し直せば直る見込みがある。</summary>
public sealed class StemModelLoadException : Exception
{
    /// <summary>作成する。</summary>
    public StemModelLoadException()
    {
    }

    /// <summary>作成する。</summary>
    public StemModelLoadException(string message)
        : base(message)
    {
    }

    /// <summary>作成する。</summary>
    public StemModelLoadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
