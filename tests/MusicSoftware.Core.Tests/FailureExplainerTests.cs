using System.Net.Http;
using System.Net.Sockets;
using MusicSoftware.Core.Services;

namespace MusicSoftware.Core.Tests
{
    /// <summary>
    /// 失敗の説明（FailureExplainer）のテスト（Issue #162、詳細設計書 2.30）。
    /// 例外の型ごとの分岐、HResult の範囲の境界（内側・外側）、包んだ例外をたどる繰り返し、
    /// 「このアプリの例外か」の複数条件（名前空間・文が空でない）の真偽の組み合わせを確かめる。
    /// </summary>
    public class FailureExplainerTests
    {
        /// <summary>このアプリの例外の代わり（名前空間が MusicSoftware で始まる）。</summary>
        private sealed class AppFailure(string message) : Exception(message);

        /// <summary>HResult を決めて作る例外。</summary>
        private static Exception WithHResult(Exception e, int hresult)
        {
            e.HResult = hresult;
            return e;
        }

        public static TheoryData<Exception, FailureCause> TypeCases() => new()
        {
            { new FileNotFoundException("x"), FailureCause.NotFound },
            { new DirectoryNotFoundException("x"), FailureCause.NotFound },
            { new DriveNotFoundException("x"), FailureCause.NotFound },
            { new PathTooLongException("x"), FailureCause.PathTooLong },
            { new UnauthorizedAccessException("x"), FailureCause.AccessDenied },
            { new InvalidDataException("x"), FailureCause.UnsupportedFormat },
            { new FormatException("x"), FailureCause.UnsupportedFormat },
            { new NotSupportedException("x"), FailureCause.UnsupportedFormat },
            { new EndOfStreamException("x"), FailureCause.UnsupportedFormat },
            { new HttpRequestException("x"), FailureCause.Network },
            { new SocketException(10060), FailureCause.Network },
            { new TimeoutException("x"), FailureCause.Network },
        };

        [Theory]
        [MemberData(nameof(TypeCases))]
        public void Explain_型ごとに原因と対処を返す(Exception error, FailureCause expected)
        {
            FailureExplanation e = FailureExplainer.Explain(error);

            Assert.Equal(expected, e.Cause);
            Assert.True(e.IsKnown);
            Assert.NotEmpty(e.CauseText);
            Assert.NotEmpty(e.Remedy);
        }

        [Theory]
        [InlineData(unchecked((int)0x80070020), FailureCause.InUse)]       // 共有違反
        [InlineData(unchecked((int)0x80070021), FailureCause.InUse)]       // ロック違反
        [InlineData(unchecked((int)0x80070070), FailureCause.DiskFull)]    // ディスクがいっぱい
        [InlineData(unchecked((int)0x80070027), FailureCause.DiskFull)]    // ハンドルのディスクがいっぱい
        [InlineData(28, FailureCause.DiskFull)]                            // ENOSPC
        [InlineData(122, FailureCause.DiskFull)]                           // EDQUOT（Linux）
        [InlineData(69, FailureCause.DiskFull)]                            // EDQUOT（macOS）
        [InlineData(unchecked((int)0x80070005), FailureCause.Unknown)]     // どれにも当たらない IOException
        public void Explain_IOExceptionはHResultで見分ける(int hresult, FailureCause expected)
        {
            Assert.Equal(expected, FailureExplainer.Explain(WithHResult(new IOException("x"), hresult)).Cause);
        }

        [Theory]
        [InlineData(unchecked((int)0xC00CFFFF), FailureCause.Unknown)]           // Media Foundation の範囲の直前
        [InlineData(unchecked((int)0xC00D0000), FailureCause.UnsupportedFormat)] // 範囲の最初
        [InlineData(unchecked((int)0xC00D36C4), FailureCause.UnsupportedFormat)] // MF_E_UNSUPPORTED_BYTESTREAM_TYPE
        [InlineData(unchecked((int)0xC00DFFFF), FailureCause.UnsupportedFormat)] // 範囲の最後
        [InlineData(unchecked((int)0xC00E0000), FailureCause.Unknown)]           // 範囲の直後
        [InlineData(unchecked((int)0x8888FFFF), FailureCause.Unknown)]           // WASAPI の範囲の直前
        [InlineData(unchecked((int)0x88890000), FailureCause.Device)]            // 範囲の最初
        [InlineData(unchecked((int)0x88890004), FailureCause.Device)]            // AUDCLNT_E_DEVICE_INVALIDATED
        [InlineData(unchecked((int)0x8889FFFF), FailureCause.Device)]            // 範囲の最後
        [InlineData(unchecked((int)0x888A0000), FailureCause.Unknown)]           // 範囲の直後
        public void Explain_COMの失敗はHResultの範囲で見分ける(int hresult, FailureCause expected)
        {
            Assert.Equal(expected, FailureExplainer.Explain(WithHResult(new Exception("x"), hresult)).Cause);
        }

        [Fact]
        public void Explain_MmExceptionという名前の例外はデバイスの失敗()
        {
            Assert.Equal(FailureCause.Device, FailureExplainer.Explain(new FakeNAudio.MmException("x")).Cause);
        }

        [Fact]
        public void Explain_このアプリの例外は文をそのまま原因にして対処は空()
        {
            FailureExplanation e = FailureExplainer.Explain(new AppFailure("同じ名前のトラックがあります。"));

            Assert.Equal(FailureCause.App, e.Cause);
            Assert.Equal("同じ名前のトラックがあります。", e.CauseText);
            Assert.Equal(string.Empty, e.Remedy);
            Assert.True(e.IsKnown);
        }

        [Fact]
        public void Explain_このアプリの例外でも文が空なら見分けられない()
        {
            // 名前空間は真・文が空でないは偽
            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(new AppFailure(string.Empty)).Cause);
        }

        [Fact]
        public void Explain_ほかの名前空間の例外は文があっても見分けられない()
        {
            // 名前空間は偽（文があっても見ない）
            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(new FakeNAudio.OtherException("x")).Cause);
        }

        [Fact]
        public void Explain_名前空間のない例外は見分けられない()
        {
            // 名前空間が null（?. が null を返す）
            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(new GlobalFailure("x")).Cause);
        }

        /// <summary>このアプリのコード（名前空間 MusicSoftware）の中で投げて受け取る。</summary>
        private static Exception ThrownByApp(Func<Exception> create)
        {
            try
            {
                throw create();
            }
            catch (Exception e)
            {
                return e;
            }
        }

        [Fact]
        public void Explain_このアプリが日本語の文で投げたNETの例外は文を原因にする()
        {
            // 自分の型は偽・投げた場所はこのアプリで日本語を含む → 真。型から見分けられない → 対処は空
            FailureExplanation e = FailureExplainer.Explain(ThrownByApp(() => new InvalidOperationException("録音中は変えられません。")));

            Assert.Equal(FailureCause.App, e.Cause);
            Assert.Equal("録音中は変えられません。", e.CauseText);
            Assert.Equal(string.Empty, e.Remedy);
        }

        [Fact]
        public void Explain_このアプリが日本語の文で投げた形式の例外は文を原因にして形式の対処を足す()
        {
            FailureExplanation e = FailureExplainer.Explain(ThrownByApp(() => new InvalidDataException("プロジェクトの版が新しすぎます。")));

            Assert.Equal(FailureCause.UnsupportedFormat, e.Cause);
            Assert.Equal("プロジェクトの版が新しすぎます。", e.CauseText);
            Assert.Contains("保存し直した", e.Remedy);
        }

        [Fact]
        public void Explain_このアプリが英語の文で投げた例外は文を使わない()
        {
            // 投げた場所はこのアプリ・日本語を含まない → 偽
            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(ThrownByApp(() => new InvalidOperationException("bad state"))).Cause);
        }

        [Fact]
        public void Explain_ほかの場所で日本語の文で投げた例外は文を使わない()
        {
            // 投げた場所はこのアプリでない・日本語を含む → 偽（Windows の日本語の .NET・OS の文など）
            Exception error = FakeNAudio.Thrower.Catch("別のプロセスが使用中です。");

            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(error).Cause);
        }

        [Fact]
        public void Explain_投げていない例外は投げた場所がないので文を使わない()
        {
            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(new InvalidOperationException("日本語の文")).Cause);
        }

        [Fact]
        public void Explain_型に属さないメソッドで投げた例外は文を使わない()
        {
            // 投げた場所はあるが DeclaringType が null（動的に作ったメソッド）
            var method = new System.Reflection.Emit.DynamicMethod("ThrowJapanese", null, Type.EmptyTypes);
            var il = method.GetILGenerator();
            il.Emit(System.Reflection.Emit.OpCodes.Ldstr, "日本語の文");
            il.Emit(System.Reflection.Emit.OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
            il.Emit(System.Reflection.Emit.OpCodes.Throw);
            var action = method.CreateDelegate<Action>();

            Exception error = Assert.Throws<InvalidOperationException>(action);

            Assert.Equal(FailureCause.Unknown, FailureExplainer.Explain(error).Cause);
        }

        [Theory]
        [InlineData("\u3040", true)]   // ひらがなの範囲の最初
        [InlineData("\u30FF", true)]   // カタカナの範囲の最後
        [InlineData("\u4E00", true)]   // 漢字の範囲の最初
        [InlineData("\u9FFF", true)]   // 漢字の範囲の最後
        [InlineData("a\u3042", true)]  // 2文字目で見つかる
        [InlineData("\u303F", false)]  // ひらがなの直前
        [InlineData("\u3100", false)]  // カタカナの直後
        [InlineData("\u4DFF", false)]  // 漢字の直前
        [InlineData("\uA000", false)]  // 漢字の直後
        [InlineData("", false)]        // 文が空
        public void Explain_日本語を含むかは文字の範囲で見分ける(string message, bool japanese)
        {
            FailureCause cause = FailureExplainer.Explain(ThrownByApp(() => new InvalidOperationException(message))).Cause;

            Assert.Equal(japanese ? FailureCause.App : FailureCause.Unknown, cause);
        }

        [Fact]
        public void Explain_見分けられないときは意見送信を案内する()
        {
            FailureExplanation e = FailureExplainer.Explain(new InvalidOperationException("x"));

            Assert.Equal(FailureCause.Unknown, e.Cause);
            Assert.False(e.IsKnown);
            Assert.Equal(FailureExplainer.UnknownRemedy, e.Remedy);
            Assert.Contains("意見・要望を送る", e.Remedy);
        }

        [Fact]
        public void Explain_外側で見分けられれば内側は見ない()
        {
            var error = new UnauthorizedAccessException("x", new FileNotFoundException("y"));

            Assert.Equal(FailureCause.AccessDenied, FailureExplainer.Explain(error).Cause);
        }

        [Fact]
        public void Explain_外側で見分けられなければ内側をたどる()
        {
            var error = new InvalidOperationException("a", new InvalidOperationException("b", new FileNotFoundException("c")));

            Assert.Equal(FailureCause.NotFound, FailureExplainer.Explain(error).Cause);
        }

        [Fact]
        public void Explain_ひとつだけ包んだAggregateExceptionは中を見る()
        {
            var error = new AggregateException(new PathTooLongException("x"));

            Assert.Equal(FailureCause.PathTooLong, FailureExplainer.Explain(error).Cause);
        }

        [Fact]
        public void Explain_ふたつ以上包んだAggregateExceptionは最初の中を見る()
        {
            // InnerExceptions.Count が 1 でない → InnerException（最初のもの）
            var error = new AggregateException(new TimeoutException("x"), new FileNotFoundException("y"));

            Assert.Equal(FailureCause.Network, FailureExplainer.Explain(error).Cause);
        }

        [Fact]
        public void Explain_nullは例外()
        {
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.Explain(null!));
        }

        [Fact]
        public void Compose_対処があれば原因と対処の2行を足す()
        {
            string text = FailureExplainer.Compose("書き出せませんでした。", new FileNotFoundException("x"));

            Assert.Equal(
                "書き出せませんでした。\n\n原因：ファイルまたはフォルダが見つかりません。\n対処：移動・削除・名前の変更をしていないか、USB メモリなどを外していないかを確かめて、もう一度選んでください。",
                text);
        }

        [Fact]
        public void Compose_対処が空なら原因だけ()
        {
            string text = FailureExplainer.Compose("開けませんでした。", new AppFailure("版が新しすぎます。"));

            Assert.Equal("開けませんでした。\n\n原因：版が新しすぎます。", text);
        }

        [Fact]
        public void Compose_見分けられないときも原因と対処を出す()
        {
            string text = FailureExplainer.Compose("開けませんでした。", new InvalidOperationException("x"));

            Assert.Equal($"開けませんでした。\n\n原因：原因を特定できませんでした。\n対処：{FailureExplainer.UnknownRemedy}", text);
        }

        [Fact]
        public void Compose_引数のnullは例外()
        {
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.Compose(null!, new Exception()));
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.Compose("x", null!));
        }

        [Fact]
        public void Short_見分けられれば括弧で原因を足し句点は落とす()
        {
            string text = FailureExplainer.Short("読み込めませんでした。", new UnauthorizedAccessException("x"));

            Assert.Equal("読み込めませんでした。（その場所を読み書きする権限がありません（読み取り専用の場所やファイルです））", text);
        }

        [Fact]
        public void Short_見分けられなければ何ができなかったかだけ()
        {
            Assert.Equal("読み込めませんでした。", FailureExplainer.Short("読み込めませんでした。", new InvalidOperationException("x")));
        }

        [Fact]
        public void Short_引数のnullは例外()
        {
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.Short(null!, new Exception()));
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.Short("x", null!));
        }

        [Fact]
        public void TechnicalDetail_内側の例外まで型と元の文を1行ずつ()
        {
            var error = new InvalidOperationException("outer", new IOException("inner"));

            Assert.Equal("System.InvalidOperationException: outer\nSystem.IO.IOException: inner", FailureExplainer.TechnicalDetail(error));
        }

        [Fact]
        public void TechnicalDetail_包んでいなければ1行()
        {
            Assert.Equal("System.TimeoutException: t", FailureExplainer.TechnicalDetail(new TimeoutException("t")));
        }

        [Fact]
        public void TechnicalDetail_nullは例外()
        {
            Assert.Throws<ArgumentNullException>(() => FailureExplainer.TechnicalDetail(null!));
        }
    }
}

namespace FakeNAudio
{
    /// <summary>NAudio の MmException の代わり（名前だけで見分けることを確かめる）。</summary>
    public sealed class MmException(string message) : Exception(message);

    /// <summary>このアプリ以外の場所で例外を投げて受け取る。</summary>
    public static class Thrower
    {
        public static Exception Catch(string message)
        {
            try
            {
                throw new InvalidOperationException(message);
            }
            catch (Exception e)
            {
                return e;
            }
        }
    }

    /// <summary>このアプリ以外の名前空間の例外。</summary>
    public sealed class OtherException(string message) : Exception(message);
}

/// <summary>名前空間のない例外。</summary>
public sealed class GlobalFailure(string message) : Exception(message);
