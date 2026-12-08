using System.Net;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>スマホのブラウザに表示する受け取りページ（HTML）。</summary>
public static class UploadPage
{
    /// <summary>受け取りページを作る。</summary>
    /// <param name="uploadUrl">ファイルを送る先（合言葉付きの相対 URL）</param>
    /// <param name="shortcutUrl">ショートカットに貼り付ける URL</param>
    public static string Render(string uploadUrl, string shortcutUrl)
    {
        ArgumentNullException.ThrowIfNull(uploadUrl);
        ArgumentNullException.ThrowIfNull(shortcutUrl);
        return Template
            .Replace("{{UPLOAD}}", WebUtility.HtmlEncode(uploadUrl), StringComparison.Ordinal)
            .Replace("{{SHORTCUT}}", WebUtility.HtmlEncode(shortcutUrl), StringComparison.Ordinal);
    }

    /// <summary>合言葉が違うときのページを作る。</summary>
    public static string RenderInvalidKey() =>
        Head + "<h1>QR コードを読み直してください</h1>"
        + "<p>このページの合言葉が古いか、正しくありません。PC の「ツール → スマホから取り込み」画面に表示されている QR コードを、iPhone のカメラで読み直してください。</p>"
        + "</body></html>";

    private const string Head = """
<!DOCTYPE html>
<html lang="ja"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>音楽ソフトへ送る</title>
<style>
body{font-family:-apple-system,BlinkMacSystemFont,sans-serif;margin:0;padding:16px;background:#1e1f22;color:#e6e6e6;line-height:1.6;word-break:break-word}
h1{font-size:1.3em;margin:0 0 12px}
h2{font-size:1.05em;margin:24px 0 8px}
.card{background:#2b2d31;border-radius:12px;padding:16px;margin-bottom:16px}
label.pick{display:block;text-align:center;background:#3d7eff;color:#fff;border-radius:10px;padding:16px;font-size:1.1em;font-weight:bold}
input[type=file]{display:none}
progress{width:100%;height:12px;margin-top:12px}
#status{margin-top:8px;white-space:pre-wrap}
.url{width:100%;box-sizing:border-box;padding:8px;border-radius:8px;border:1px solid #555;background:#1e1f22;color:#e6e6e6;font-size:.85em}
button{margin-top:8px;padding:10px 14px;border:0;border-radius:8px;background:#4a4d55;color:#fff;font-size:1em}
ol{padding-left:1.3em}
.note{color:#a8abb3;font-size:.9em}
</style></head><body>
""";

    private const string Template = Head + """
<h1>🎵 音楽ソフトへ送る</h1>
<div class="card">
<label class="pick" for="file">録音ファイルを選んで送る</label>
<input id="file" type="file" multiple accept="audio/*,.m4a,.wav,.mp3,.aac">
<progress id="bar" max="100" value="0" hidden></progress>
<div id="status"></div>
<p class="note">送れる形式：m4a・wav・mp3・aac（1ファイル 500MB まで）。PC と同じ Wi-Fi につないでください。</p>
</div>

<h2>ボイスメモから送るには</h2>
<div class="card">
<p>ボイスメモの録音は、このページから直接は選べません。次のどちらかの方法で送れます。</p>
<p><b>おすすめ：</b>下の「ショートカット」を一度作っておくと、ボイスメモの共有ボタンから「音楽ソフトへ送る」を選ぶだけで届きます。</p>
<p><b>または：</b>ボイスメモで録音の「…」→「共有」→「"ファイル"に保存」を選んでから、上のボタンで選びます。</p>
</div>

<h2>ショートカット用の URL</h2>
<div class="card">
<p class="note">ショートカットの「URL の内容を取得」に貼り付けます。作り方は PC の受け取り画面と手順書（PDF）を見てください。</p>
<input id="url" class="url" type="text" readonly value="{{SHORTCUT}}">
<button id="copy" type="button">URL をコピー</button>
</div>

<script>
const uploadUrl = "{{UPLOAD}}".replace(/&amp;/g, "&");
const input = document.getElementById("file");
const bar = document.getElementById("bar");
const status = document.getElementById("status");
input.addEventListener("change", () => {
  if (!input.files.length) return;
  const form = new FormData();
  for (const f of input.files) form.append("file", f, f.name);
  const xhr = new XMLHttpRequest();
  xhr.open("POST", uploadUrl);
  bar.hidden = false; bar.value = 0;
  status.textContent = "送っています…";
  xhr.upload.onprogress = e => { if (e.lengthComputable) bar.value = e.loaded / e.total * 100; };
  xhr.onload = () => { bar.value = 100; status.textContent = xhr.responseText; input.value = ""; };
  xhr.onerror = () => { status.textContent = "送れませんでした。PC と同じ Wi-Fi か、PC の受け取りが止まっていないか確認してください。"; };
  xhr.send(form);
});
document.getElementById("copy").addEventListener("click", () => {
  const url = document.getElementById("url");
  url.select(); url.setSelectionRange(0, 9999);
  let ok = false;
  try { ok = document.execCommand("copy"); } catch (e) { ok = false; }
  document.getElementById("copy").textContent = ok ? "コピーしました" : "長押しでコピーしてください";
});
</script>
</body></html>
""";
}
