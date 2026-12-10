using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Mv2Enabler;

internal sealed record DevToolsTarget(
    string? Id,
    string? Type,
    string? Title,
    string? Url,
    string? WebSocketDebuggerUrl);

internal static class ChromeDevTools
{
    public static int WaitForPort(string profilePath, Process process, TimeSpan timeout)
    {
        var activePortFile = Path.Combine(profilePath, "DevToolsActivePort");
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException($"Chrome exited early with code {process.ExitCode}.");
            }

            if (File.Exists(activePortFile))
            {
                try
                {
                    using var stream = new FileStream(
                        activePortFile,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream);
                    var firstLine = reader.ReadLine();
                    if (int.TryParse(firstLine, out var port))
                    {
                        return port;
                    }
                }
                catch (IOException)
                {
                    // Chrome may still be creating the file; retry until timeout.
                }
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException("Chrome did not publish DevToolsActivePort.");
    }

    public static IReadOnlyList<DevToolsTarget> GetTargets(int port)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var json = client.GetStringAsync($"http://127.0.0.1:{port}/json/list").GetAwaiter().GetResult();
        return JsonSerializer.Deserialize<List<DevToolsTarget>>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
    }

    public static string CreateTarget(int port, string url)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var versionJson = client.GetStringAsync($"http://127.0.0.1:{port}/json/version")
            .GetAwaiter()
            .GetResult();
        using var version = JsonDocument.Parse(versionJson);
        if (!version.RootElement.TryGetProperty("webSocketDebuggerUrl", out var webSocketUrl))
        {
            throw new InvalidOperationException("DevTools browser WebSocket URL was not published.");
        }

        var response = SendCommand(
            webSocketUrl.GetString()!,
            "Target.createTarget",
            new { url },
            targetContext: "browser");
        if (!response.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("targetId", out var targetId))
        {
            throw new InvalidOperationException($"DevTools did not return a target ID for '{url}'.");
        }

        return targetId.GetString() ?? throw new InvalidOperationException("DevTools returned an empty target ID.");
    }

    public static void Navigate(string webSocketDebuggerUrl, string url)
    {
        _ = SendCommand(webSocketDebuggerUrl, "Page.navigate", new { url }, targetContext: url);
    }

    public static JsonElement EvaluateOnExtensionTarget(DevToolsTarget target, string expression)
    {
        if (target.Url is null ||
            !target.Url.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing Runtime.evaluate on non-extension target '{target.Url ?? "<null>"}'.");
        }

        if (string.IsNullOrWhiteSpace(target.WebSocketDebuggerUrl))
        {
            throw new InvalidOperationException(
                $"Extension target '{target.Url}' did not expose a WebSocket debugger URL.");
        }

        return Evaluate(target.WebSocketDebuggerUrl, expression, target.Url);
    }

    public static JsonElement Evaluate(
        string webSocketDebuggerUrl,
        string expression,
        string? targetContext = null)
    {
        return SendCommand(
            webSocketDebuggerUrl,
            "Runtime.evaluate",
            new { expression, awaitPromise = true, returnByValue = true },
            targetContext);
    }

    private static JsonElement SendCommand(
        string webSocketDebuggerUrl,
        string method,
        object parameters,
        string? targetContext = null)
    {
        using var socket = new ClientWebSocket();
        socket.ConnectAsync(new Uri(webSocketDebuggerUrl), CancellationToken.None).GetAwaiter().GetResult();
        var request = JsonSerializer.Serialize(new { id = 1, method, @params = parameters });
        var requestBytes = Encoding.UTF8.GetBytes(request);
        socket.SendAsync(requestBytes, WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult();

        var buffer = new byte[16 * 1024];
        using var response = new MemoryStream();
        var contextSuffix = string.IsNullOrWhiteSpace(targetContext) ? string.Empty : $" (target: {targetContext})";

        while (true)
        {
            var received = socket.ReceiveAsync(buffer, CancellationToken.None).GetAwaiter().GetResult();
            response.Write(buffer, 0, received.Count);
            if (!received.EndOfMessage)
            {
                continue;
            }

            using var document = JsonDocument.Parse(response.ToArray());
            if (document.RootElement.TryGetProperty("id", out var id) && id.GetInt32() == 1)
            {
                if (document.RootElement.TryGetProperty("error", out var error))
                {
                    throw new InvalidOperationException($"DevTools {method} failed{contextSuffix}: {error}");
                }

                if (document.RootElement.TryGetProperty("result", out var result) &&
                    result.TryGetProperty("exceptionDetails", out var exceptionDetails))
                {
                    throw new InvalidOperationException(
                        $"DevTools {method} raised an exception{contextSuffix}: {exceptionDetails}");
                }

                return document.RootElement.Clone();
            }

            response.SetLength(0);
        }
    }
}