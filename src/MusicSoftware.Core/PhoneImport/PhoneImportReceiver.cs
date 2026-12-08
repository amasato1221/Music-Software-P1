namespace MusicSoftware.Core.PhoneImport;

/// <summary>受け取った1ファイルの結果。</summary>
/// <param name="Time">受け取った時刻</param>
/// <param name="OriginalName">スマホでのファイル名</param>
/// <param name="SavedPath">保存したファイル（失敗した場合は null）</param>
/// <param name="Success">うまくいったか</param>
/// <param name="Message">結果の説明（画面とスマホに表示する）</param>
public sealed record PhoneImportResult(DateTimeOffset Time, string OriginalName, string? SavedPath, bool Success, string Message);

/// <summary>
/// 受け取ったファイルを「スマホから」フォルダに保存し（m4a・aac は WAV に変換）、取り込み先へ渡す。
/// </summary>
public sealed class PhoneImportReceiver
{
    private readonly IAudioFileConverter _converter;
    private readonly Func<string, string> _deliver;
    private readonly TimeProvider _time;
    private readonly object _lock = new();

    /// <summary>作成する。</summary>
    /// <param name="inboxFolder">保存先のフォルダ</param>
    /// <param name="converter">WAV への変換</param>
    /// <param name="deliver">取り込み先へ渡す処理（保存したファイルを受け取り、結果の説明を返す）</param>
    /// <param name="time">時刻</param>
    public PhoneImportReceiver(string inboxFolder, IAudioFileConverter converter, Func<string, string> deliver, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inboxFolder);
        InboxFolder = inboxFolder;
        _converter = converter ?? throw new ArgumentNullException(nameof(converter));
        _deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>保存先のフォルダ</summary>
    public string InboxFolder { get; }

    /// <summary>今の時刻</summary>
    public DateTimeOffset Now => _time.GetLocalNow();

    /// <summary>受信中のデータを書く一時ファイルの場所を作る（フォルダがなければ作る）。</summary>
    public string CreateTempPath()
    {
        Directory.CreateDirectory(InboxFolder);
        return Path.Combine(InboxFolder, $".receiving-{Guid.NewGuid():N}.part");
    }

    /// <summary>受信し終えた一時ファイルを保存・変換して取り込み先へ渡す。一時ファイルは必ず消える。</summary>
    /// <param name="tempPath">受信したデータ</param>
    /// <param name="originalName">スマホでのファイル名</param>
    public PhoneImportResult Process(string tempPath, string originalName)
    {
        ArgumentNullException.ThrowIfNull(tempPath);
        ArgumentNullException.ThrowIfNull(originalName);
        DateTimeOffset now = Now;
        string baseName = UploadFileName.ToSafeBaseName(originalName);
        bool convert = UploadFileName.NeedsConversion(originalName);
        string extension = convert ? ".wav" : UploadFileName.GetExtension(originalName);
        string? destination = null;
        try
        {
            // 同時に届いたファイルが同じ名前を取り合わないよう、名前を決めて場所を確保するまでをまとめる
            lock (_lock)
            {
                destination = MakeUniquePath(baseName, extension);
                File.WriteAllBytes(destination, Array.Empty<byte>());
            }

            if (convert)
            {
                _converter.ConvertToWav(tempPath, destination);
            }
            else
            {
                File.Move(tempPath, destination, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TryDelete(destination);
            return new PhoneImportResult(now, originalName, null, false, $"保存できませんでした（{ex.Message}）");
        }
        finally
        {
            TryDelete(tempPath);
        }

        try
        {
            string delivered = _deliver(destination);
            return new PhoneImportResult(now, originalName, destination, true, delivered);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new PhoneImportResult(now, originalName, destination, false, $"保存しましたが、取り込み先へ渡せませんでした（{ex.Message}）");
        }
    }

    /// <summary>同じ名前があれば「名前 (2)」のように番号を付けた場所を返す。</summary>
    public string MakeUniquePath(string baseName, string extension)
    {
        string path = Path.Combine(InboxFolder, baseName + extension);
        for (int i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(InboxFolder, $"{baseName} ({i}){extension}");
        }

        return path;
    }

    /// <summary>ファイルを消す。消せなくても例外は出さない。</summary>
    public static void TryDelete(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 次の起動で残っていても害はない
        }
    }
}
