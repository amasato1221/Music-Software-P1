using System.ComponentModel;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Feedback;
using MusicSoftware.Core.ViewModels;

namespace MusicSoftware.Core.Tests.Feedback;

/// <summary>「意見・要望を送る」画面の動き（テスト仕様書 F-30〜）。</summary>
public class FeedbackViewModelTests
{
    private readonly FakeFeedbackSender _sender = new();
    private readonly FeedbackSession _session = new();
    private int _logReads;

    private FeedbackViewModel Create(byte[]? screenshot = null, string? log = "ログ") =>
        new(_sender, _session, new PrivacyScrubber("taro", "TARO-PC"), () =>
        {
            _logReads++;
            return log;
        }, screenshot);

    [Fact]
    public void 初期状態()
    {
        FeedbackViewModel vm = Create();
        Assert.Equal(3, vm.Kinds.Count);
        Assert.Equal(FeedbackKind.Bug, vm.SelectedKind.Kind);
        Assert.Equal("不具合", vm.SelectedKind.Label);
        Assert.Empty(vm.Message);
        Assert.Empty(vm.Name);
        Assert.Empty(vm.Email);
        Assert.True(vm.IncludeLog);          // ログは初期オン
        Assert.False(vm.IncludeScreenshot);  // 画像は初期オフ
        Assert.False(vm.HasScreenshot);
        Assert.Null(vm.Screenshot);
        Assert.False(vm.IsSending);
        Assert.False(vm.IsSent);
        Assert.Empty(vm.StatusText);
        Assert.Equal("0 / 4000", vm.MessageLengthText);
        Assert.False(vm.SendCommand.CanExecute(null));
    }

    [Fact]
    public void 引数がnullなら例外()
    {
        var scrubber = new PrivacyScrubber(null, null);
        Assert.Throws<ArgumentNullException>(() => new FeedbackViewModel(null!, _session, scrubber, () => null, null));
        Assert.Throws<ArgumentNullException>(() => new FeedbackViewModel(_sender, null!, scrubber, () => null, null));
        Assert.Throws<ArgumentNullException>(() => new FeedbackViewModel(_sender, _session, null!, () => null, null));
        Assert.Throws<ArgumentNullException>(() => new FeedbackViewModel(_sender, _session, scrubber, null!, null));
    }

    [Fact]
    public void 入力欄_nullは空にし_本文の変更で文字数と送信可否を通知()
    {
        FeedbackViewModel vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        int canExecuteChanged = 0;
        vm.SendCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        vm.Message = " 音 ";
        Assert.Equal("1 / 4000", vm.MessageLengthText);
        Assert.Contains(nameof(FeedbackViewModel.MessageLengthText), changed);
        Assert.Equal(1, canExecuteChanged);
        Assert.True(vm.SendCommand.CanExecute(null));

        vm.Message = " 音 ";      // 同じ値なら通知しない
        Assert.Equal(1, canExecuteChanged);

        vm.Message = null!;
        vm.Name = null!;
        vm.Email = null!;
        Assert.Empty(vm.Message);
        Assert.Empty(vm.Name);
        Assert.Empty(vm.Email);

        vm.SelectedKind = vm.Kinds[2];
        Assert.Equal(FeedbackKind.Other, vm.SelectedKind.Kind);
        vm.SelectedKind = null!;     // 選択なしは先頭に戻す
        Assert.Equal(FeedbackKind.Bug, vm.SelectedKind.Kind);
    }

    public static TheoryData<byte[]?, bool, bool> ScreenshotCases => new()
    {
        // 画像があるか × オンにしたか → 実際にオンになるか
        { new byte[] { 1 }, true, true },
        { new byte[] { 1 }, false, false },
        { null, true, false },
        { Array.Empty<byte>(), true, false },
    };

    [Theory]
    [MemberData(nameof(ScreenshotCases))]
    public void 画像がないときは画像を添えられない(byte[]? image, bool turnOn, bool expected)
    {
        FeedbackViewModel vm = Create(image);
        vm.IncludeScreenshot = turnOn;
        Assert.Equal(expected, vm.IncludeScreenshot);
        Assert.Equal(image is { Length: > 0 }, vm.HasScreenshot);
    }

    [Fact]
    public async Task 送信成功_内容を渡し_数を数え_閉じる合図を出す()
    {
        FeedbackViewModel vm = Create(new byte[] { 7 });
        int sentEvents = 0;
        vm.Sent += (_, _) => sentEvents++;
        vm.SelectedKind = vm.Kinds[1];
        vm.Message = "テンポを細かく";
        vm.Name = "山田";
        vm.Email = "y@a.jp";
        vm.IncludeScreenshot = true;

        Assert.True(await vm.SendAsync());

        FeedbackRequest r = Assert.Single(_sender.Requests);
        Assert.Equal("【要望】テンポを細かく", r.Message);
        Assert.Equal("山田", r.Name);
        Assert.Equal("y@a.jp", r.Email);
        Assert.Equal("ログ", r.Log);
        Assert.Equal(new byte[] { 7 }, r.Screenshot);
        Assert.Equal(1, _session.SentCount);
        Assert.True(vm.IsSent);
        Assert.False(vm.IsSending);
        Assert.Contains("送信しました", vm.StatusText);
        Assert.Equal(1, sentEvents);
        Assert.False(vm.SendCommand.CanExecute(null));   // 送った後は二重に送らない
        Assert.False(await vm.SendAsync());
        Assert.Single(_sender.Requests);
    }

    [Fact]
    public async Task ログを添えないときはログを読まない()
    {
        FeedbackViewModel vm = Create();
        vm.Message = "x";
        vm.IncludeLog = false;
        Assert.True(await vm.SendAsync());
        Assert.Equal(0, _logReads);
        Assert.Null(_sender.Requests[0].Log);
    }

    [Fact]
    public async Task 本文が空なら送らない()
    {
        FeedbackViewModel vm = Create();
        vm.Message = "   ";
        Assert.False(await vm.SendAsync());
        Assert.Empty(_sender.Requests);
    }

    [Fact]
    public async Task 入力に問題があれば理由を出して送らない()
    {
        FeedbackViewModel vm = Create();
        vm.Message = "x";
        vm.Email = "abc";
        Assert.False(await vm.SendAsync());
        Assert.Empty(_sender.Requests);
        Assert.Contains("メールアドレス", vm.StatusText);
        Assert.False(vm.IsSent);
    }

    [Fact]
    public async Task 起動中の上限を超えたら送らない()
    {
        for (int i = 0; i < FeedbackPolicy.MaxPerSession; i++)
        {
            _session.MarkSent();
        }

        FeedbackViewModel vm = Create();
        vm.Message = "x";
        Assert.False(await vm.SendAsync());
        Assert.Empty(_sender.Requests);
        Assert.Contains("5 件まで", vm.StatusText);
    }

    [Theory]
    [InlineData(false)]   // 送り先が false を返した
    [InlineData(true)]    // 送り先が例外を投げた
    public async Task 送信失敗_入力を残して再送できる(bool throws)
    {
        _sender.Result = false;
        _sender.Throws = throws;
        FeedbackViewModel vm = Create();
        int sentEvents = 0;
        vm.Sent += (_, _) => sentEvents++;
        vm.Message = "落ちる";

        Assert.False(await vm.SendAsync());
        Assert.Equal("落ちる", vm.Message);
        Assert.Contains("送信できませんでした", vm.StatusText);
        Assert.False(vm.IsSent);
        Assert.False(vm.IsSending);
        Assert.Equal(0, _session.SentCount);
        Assert.Equal(0, sentEvents);
        Assert.True(vm.SendCommand.CanExecute(null));

        _sender.Result = true;
        _sender.Throws = false;
        Assert.True(await vm.SendAsync());
        Assert.Equal(1, _session.SentCount);
    }

    [Fact]
    public async Task 送信中は送信ボタンを押せない()
    {
        var gate = new TaskCompletionSource<bool>();
        _sender.Gate = gate.Task;
        FeedbackViewModel vm = Create();
        vm.Message = "x";
        var states = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FeedbackViewModel.IsSending))
            {
                states.Add(vm.IsSending);
            }
        };

        Task<bool> sending = vm.SendAsync();
        Assert.True(vm.IsSending);
        Assert.Equal("送信しています…", vm.StatusText);
        Assert.False(vm.SendCommand.CanExecute(null));
        Assert.False(await vm.SendAsync());   // 送信中にもう一度押しても送らない

        gate.SetResult(true);
        Assert.True(await sending);
        Assert.Equal(new[] { true, false }, states);
        Assert.Single(_sender.Requests);
    }

    [Fact]
    public void 送信ボタン_コマンドから送る()
    {
        FeedbackViewModel vm = Create();
        vm.Message = "x";
        vm.SendCommand.Execute(null);
        Assert.Single(_sender.Requests);
    }

    private sealed class FakeFeedbackSender : IFeedbackSender
    {
        public List<FeedbackRequest> Requests { get; } = new();

        public bool Result { get; set; } = true;

        public bool Throws { get; set; }

        public Task<bool>? Gate { get; set; }

        public async Task<bool> SendAsync(FeedbackRequest request)
        {
            Requests.Add(request);
            if (Throws)
            {
                throw new InvalidOperationException("送れない");
            }

            return Gate is null ? Result : await Gate;
        }
    }
}
