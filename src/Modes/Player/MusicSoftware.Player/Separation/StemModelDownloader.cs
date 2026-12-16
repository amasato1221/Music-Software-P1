namespace MusicSoftware.Player.Separation;

/// <summary>
/// AI モデルを取得して保存する。いったん「.part」に書き、大きさとモデルとして開けるかを確かめてから本来の名前にする
/// （途中で止まったり壊れたファイルを、取得済みと誤らないため）。
/// </summary>
public sealed class StemModelDownloader
{
    private const int BufferSize = 81920;
    private readonly StemSeparationDependencies _deps;
    private readonly StemModelSpec _spec;

    /// <summary>作成する。</summary>
    /// <param name="deps">部品</param>
    /// <param name="spec">取得するモデル（省略時は 4パート版）</param>
    public StemModelDownloader(StemSeparationDependencies deps, StemModelSpec? spec = null)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        _spec = spec ?? StemModelInfo.Four;
    }

    /// <summary>取得するモデル</summary>
    public StemModelSpec Spec => _spec;

    /// <summary>取得済みか</summary>
    public bool IsInstalled => _deps.FileExists(_deps.ModelPathFor(_spec));

    /// <summary>
    /// 取得する。
    /// </summary>
    /// <param name="url">取得先</param>
    /// <param name="progress">受け取ったバイト数と全体のバイト数（不明なら null）</param>
    /// <param name="cancellationToken">中止</param>
    /// <exception cref="HttpRequestException">通信の失敗</exception>
    /// <exception cref="InvalidDataException">ファイルが小さすぎる、またはモデルとして開けない</exception>
    public async Task DownloadAsync(string url, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        string target = _deps.ModelPathFor(_spec);
        string part = target + ".part";
        _deps.CreateDirectory(_deps.ModelFolder);
        try
        {
            long received = 0;
            using (HttpClient client = _deps.CreateHttpClient())
            using (HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                long? total = response.Content.Headers.ContentLength;
                using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using Stream output = _deps.OpenWrite(part);
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                    progress?.Invoke(received, total);
                }
            }

            if (received < StemModelInfo.MinBytes)
            {
                throw new InvalidDataException($"取得したファイルが小さすぎます（{received:N0} バイト）。取得先が変わった可能性があります。");
            }

            // モデルとして開けるか（形も含めて）確かめる
            _deps.OpenModel(part, _spec.StemCount, OnnxComputeOptions.CpuOnly).Dispose();   // ファイルの確認だけなので GPU は使わない
            _deps.MoveFile(part, target);
        }
        catch
        {
            _deps.DeleteFile(part);
            throw;
        }
    }
}
