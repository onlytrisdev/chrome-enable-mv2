using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Mv2Enabler;

internal sealed record BlockingCheck(bool ControlReachedServer, bool BlockedByClient,
    bool ExtensionSawRequest, bool BlockedReachedServer)
{
    public bool Passed => ControlReachedServer && BlockedByClient && ExtensionSawRequest && !BlockedReachedServer;

    // Require a positive control, Chrome's explicit cancellation and the fixture's
    // own event receipt. A timeout or an ordinary network failure is never a pass.
    internal static async Task<BlockingCheck> RunAsync(int port, DevToolsTarget background)
    {
        if (background.WebSocketDebuggerUrl is null)
            throw new InvalidOperationException("Missing background debugger target.");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        using var response = await client.PutAsync($"http://127.0.0.1:{port}/json/new?about:blank", null);
        response.EnsureSuccessStatusCode();
        using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var socket = page.RootElement.GetProperty("webSocketDebuggerUrl").GetString()
            ?? throw new InvalidOperationException("Missing test tab debugger target.");

        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var prefix = $"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/mv2-check/{Guid.NewGuid():N}/";
        var control = new Uri(prefix + "control");
        var blocked = new Uri(prefix + "block");
        var controlSeen = false;
        var blockedSeen = false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var serve = ServeAsync();
        bool canceled;
        bool observed;
        try
        {
            var controlResult = ChromeDevTools.Navigate(socket, control.AbsoluteUri);
            if (controlResult.TryGetProperty("errorText", out _))
                throw new InvalidOperationException("Chrome could not reach the loopback control page.");
            var result = ChromeDevTools.Navigate(socket, blocked.AbsoluteUri);
            canceled = result.TryGetProperty("errorText", out var error) &&
                error.GetString() == "net::ERR_BLOCKED_BY_CLIENT";
            var receipt = ChromeDevTools.Evaluate(background.WebSocketDebuggerUrl,
                "chrome.runtime.getManifest().manifest_version === 2 && globalThis.mv2LastBlocked === " +
                JsonSerializer.Serialize(blocked.AbsoluteUri));
            observed = receipt.GetProperty("result").GetProperty("result").GetProperty("value").GetBoolean();
            deadline.Token.ThrowIfCancellationRequested();
        }
        finally
        {
            await deadline.CancelAsync();
            try { await serve; }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
        }
        return new(controlSeen, canceled, observed, blockedSeen);

        async Task ServeAsync()
        {
            var token = deadline.Token;
            while (true)
            {
                using var client = await server.AcceptTcpClientAsync(token);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                var line = await reader.ReadLineAsync(token);
                if (line is null) continue;
                if (line == $"GET {control.AbsolutePath} HTTP/1.1") controlSeen = true;
                if (line == $"GET {blocked.AbsolutePath} HTTP/1.1") blockedSeen = true;
                while (await reader.ReadLineAsync(token) is { Length: > 0 }) { }
                await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: 2\r\nCache-Control: no-store\r\nConnection: close\r\n\r\nOK"u8.ToArray(), token);
            }
        }
    }
}
