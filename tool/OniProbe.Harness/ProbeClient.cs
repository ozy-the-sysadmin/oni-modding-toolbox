namespace OniProbe.Harness;

/// <summary>
/// Talks to the probe's HTTP server inside a game: GET http://127.0.0.1:&lt;port&gt;/&lt;command&gt;, a text reply.
/// Commands are written as "path?key=value&amp;key=value" with raw values; this encodes them.
/// </summary>
public sealed class ProbeClient(int port)
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public int Port { get; } = port;

    public Uri Base => new($"http://127.0.0.1:{Port}/");

    /// <summary>The reply, or null when the server cannot be reached or does not answer in time.</summary>
    public async Task<string?> SendAsync(string command, TimeSpan timeout, CancellationToken cancel = default)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        cts.CancelAfter(timeout);
        try
        {
            return await Http.GetStringAsync(new Uri(Base, Encode(command)), cts.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    public string? Send(string command, int timeoutSeconds = 30) =>
        SendAsync(command, TimeSpan.FromSeconds(timeoutSeconds)).GetAwaiter().GetResult();

    /// <summary>Escapes each query key and value; the path stays as written.</summary>
    internal static string Encode(string command)
    {
        int q = command.IndexOf('?', StringComparison.Ordinal);
        if (q < 0)
        {
            return command;
        }
        IEnumerable<string> parts = command[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair =>
        {
            int eq = pair.IndexOf('=', StringComparison.Ordinal);
            return eq < 0 ? Uri.EscapeDataString(pair) : Uri.EscapeDataString(pair[..eq]) + "=" + Uri.EscapeDataString(pair[(eq + 1)..]);
        });
        return command[..q] + "?" + string.Join('&', parts);
    }
}
