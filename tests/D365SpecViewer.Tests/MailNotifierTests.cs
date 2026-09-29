using System.Net;
using System.Net.Sockets;
using System.Text;
using D365SpecViewer.Core;

namespace D365SpecViewer.Tests;

/// <summary>メール通知を検証する。送信は localhost に立てた簡易 SMTP で受ける。</summary>
public sealed class MailNotifierTests
{
    private static PageSnapshot Page(int no, string title, string error = "", DateTimeOffset? updated = null) => new()
    {
        DocumentKey = "03",
        No = no,
        SourceTitle = title,
        Url = $"https://learn.microsoft.com/en-us/example/{no}",
        HttpStatus = error.Length > 0 ? 404 : 200,
        Error = error,
        UpdatedAt = updated,
        FetchedAt = new DateTimeOffset(2026, 9, 29, 9, 0, 0, TimeSpan.FromHours(9)),
    };

    private static UpdateRunResult Result(params PageSnapshot[] pages)
    {
        var set = new SnapshotSet
        {
            ExtractorVersion = LearnFetcher.ExtractorVersion,
            FetchedAt = new DateTimeOffset(2026, 9, 29, 9, 0, 0, TimeSpan.FromHours(9)),
            SpecFolder = @"C:\spec",
            BaselineDate = new DateTimeOffset(2026, 9, 20, 0, 0, 0, TimeSpan.Zero),
            Pages = pages,
        };
        return new UpdateRunResult(set, null, UpdateComparer.Compare(set, null, null), @"C:\snap\latest.json");
    }

    private static UpdateRunResult WithFindings() => Result(
        Page(1, "変化のないページ", updated: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)),
        Page(2, "更新されたページ", updated: new DateTimeOffset(2026, 9, 25, 0, 0, 0, TimeSpan.Zero)),
        Page(3, "消えたページ", error: "HTTP 404 Not Found"));

    private static UpdateRunResult WithoutFindings() => Result(
        Page(1, "変化のないページ", updated: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)));

    private static MailSettings Complete() => new()
    {
        Enabled = true,
        Host = "localhost",
        Port = 25,
        From = "sender@example.test",
        To = ["ops@example.test"],
    };

    [Fact]
    public void 設定が揃っていないと送らない()
    {
        Assert.False(new MailSettings().IsComplete);
        Assert.False(new MailSettings { Enabled = true, Host = "smtp.example.test" }.IsComplete);

        var settings = Complete();
        settings.Enabled = false;
        Assert.False(settings.IsComplete);
        Assert.False(settings.ShouldSend(5));
    }

    [Fact]
    public void 送る条件が効く()
    {
        var onFindings = Complete();
        Assert.True(onFindings.ShouldSend(1));
        Assert.False(onFindings.ShouldSend(0));

        var always = Complete();
        always.Trigger = MailTrigger.Always;
        Assert.True(always.ShouldSend(0));

        var never = Complete();
        never.Trigger = MailTrigger.Never;
        Assert.False(never.ShouldSend(10));
    }

    [Fact]
    public void 件名に件数と日時が入る()
    {
        var settings = Complete();

        var subject = MailNotifier.BuildSubject(settings, WithFindings());
        Assert.StartsWith("[D365仕様] ", subject);
        Assert.Contains("要確認 2 件", subject);
        Assert.Contains("取得失敗 1 件", subject);
        Assert.Contains("2026-09-29 09:00", subject);

        Assert.Contains("要確認なし", MailNotifier.BuildSubject(settings, WithoutFindings()));
    }

    [Fact]
    public void 本文に要確認の内容と保存先が入る()
    {
        var body = MailNotifier.BuildBody(WithFindings(), @"C:\reports\report.html");

        Assert.Contains("更新されたページ", body);
        Assert.Contains("消えたページ", body);
        Assert.DoesNotContain("変化のないページ", body);
        Assert.Contains(@"C:\snap\latest.json", body);
        Assert.Contains(@"C:\reports\report.html", body);
    }

    [Fact]
    public void 設定を保存して読み直せてパスワードは書かれない()
    {
        var path = Path.Combine(Path.GetTempPath(), $"d365mail-{Guid.NewGuid():N}.json");
        try
        {
            var settings = Complete();
            settings.UserName = "smtp-user@example.test";
            settings.Trigger = MailTrigger.Always;
            settings.SubjectPrefix = "[検証]";
            settings.Save(path);

            var text = File.ReadAllText(path);
            Assert.Contains("smtp-user@example.test", text);
            Assert.Contains("Always", text);
            Assert.DoesNotContain("assword", text);   // password / Password いずれも書き出さない

            var read = MailSettings.Load(path);
            Assert.True(read.Enabled);
            Assert.Equal("localhost", read.Host);
            Assert.Equal(MailTrigger.Always, read.Trigger);
            Assert.Equal(["ops@example.test"], read.To);
            Assert.Equal("[検証]", read.SubjectPrefix);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 壊れた設定ファイルは既定値になる()
    {
        var path = Path.Combine(Path.GetTempPath(), $"d365mail-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ これは JSON ではない");
        try
        {
            Assert.False(MailSettings.Load(path).Enabled);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 要確認があればSMTPへ実際に送られる()
    {
        using var server = new StubSmtpServer();

        var settings = Complete();
        settings.Host = "127.0.0.1";
        settings.Port = server.Port;
        settings.UseStartTls = false;
        settings.AttachReport = false;

        var (sent, message) = MailNotifier.Send(settings, WithFindings(), reportPath: null);

        Assert.True(sent, message);
        var received = server.WaitForMessage(TimeSpan.FromSeconds(15));
        Assert.NotNull(received);
        Assert.Contains("MAIL FROM:<sender@example.test>", received, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RCPT TO:<ops@example.test>", received, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Subject:", received, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void 要確認がなければ送らない()
    {
        using var server = new StubSmtpServer();

        var settings = Complete();
        settings.Host = "127.0.0.1";
        settings.Port = server.Port;
        settings.UseStartTls = false;

        var (sent, message) = MailNotifier.Send(settings, WithoutFindings(), reportPath: null);

        Assert.False(sent);
        Assert.Contains("送信条件", message);
        Assert.Null(server.WaitForMessage(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void 送信できないときは理由が返る()
    {
        var settings = Complete();
        settings.Host = "127.0.0.1";
        settings.Port = 59999;   // 何も待ち受けていないポート
        settings.UseStartTls = false;

        var (sent, message) = MailNotifier.Send(settings, WithFindings(), reportPath: null);

        Assert.False(sent);
        Assert.NotEqual("", message);
    }

    /// <summary>テスト用の最小 SMTP サーバー。1 通受け取って内容を保持する。</summary>
    private sealed class StubSmtpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly TaskCompletionSource<string> _message =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public StubSmtpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        public int Port { get; }

        public string? WaitForMessage(TimeSpan timeout)
            => _message.Task.Wait(timeout) ? _message.Task.Result : null;

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _cts.Dispose();
        }

        private async Task AcceptAsync()
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\r\n" };

                var log = new StringBuilder();
                await writer.WriteLineAsync("220 stub SMTP ready");

                var inData = false;
                while (await reader.ReadLineAsync(_cts.Token) is { } line)
                {
                    log.AppendLine(line);

                    if (inData)
                    {
                        if (line == ".")
                        {
                            inData = false;
                            await writer.WriteLineAsync("250 OK queued");
                            _message.TrySetResult(log.ToString());
                        }

                        continue;
                    }

                    var verb = line.Split(' ')[0].ToUpperInvariant();
                    switch (verb)
                    {
                        case "EHLO":
                            await writer.WriteLineAsync("250-stub");
                            await writer.WriteLineAsync("250 8BITMIME");
                            break;
                        case "HELO":
                            await writer.WriteLineAsync("250 stub");
                            break;
                        case "DATA":
                            inData = true;
                            await writer.WriteLineAsync("354 send data");
                            break;
                        case "QUIT":
                            await writer.WriteLineAsync("221 bye");
                            return;
                        default:
                            await writer.WriteLineAsync("250 OK");
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // テスト終了時の切断は無視する
            }
        }
    }
}
