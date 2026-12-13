using System.Collections.Concurrent;
using GitHub.Copilot;

namespace PluginDir.Services;

/// <summary>
/// Creates one CopilotClient per user email.
/// Working directory = CopilotDir/&lt;email&gt;, so the session .jsonl files are stored there.
/// </summary>
public sealed class CopilotClientProvider(
    IWebHostEnvironment env,
    ILoggerFactory loggerFactory,
    ILogger<CopilotClientProvider> logger) : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Lazy<Task<CopilotClient>>> _clients = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>CopilotDir/&lt;email&gt;</summary>
    public string GetUserDirectory(string userEmail)
    {
        var copilotDir = "CopilotDir";
        var path = Path.Combine(env.ContentRootPath, copilotDir, userEmail.Trim().ToLowerInvariant());
        Directory.CreateDirectory(path);
        return path;
    }

    public Task<CopilotClient> GetClientAsync(string userEmail, string gitHubToken) =>
        _clients.GetOrAdd(userEmail, _ => new Lazy<Task<CopilotClient>>(() => CreateClientAsync(userEmail, gitHubToken))).Value;

    private async Task<CopilotClient> CreateClientAsync(string userEmail, string gitHubToken)
    {
        var workingDirectory = GetUserDirectory(userEmail);

        var client = new CopilotClient(new CopilotClientOptions
        {
            Mode = CopilotClientMode.Empty,
            UseLoggedInUser = false,
            GitHubToken = gitHubToken,
            BaseDirectory = workingDirectory,     // Copilot home: session-state/<sessionId>/events.jsonl
            WorkingDirectory = workingDirectory,
            Logger = loggerFactory.CreateLogger("GitHub.Copilot.SDK"),
            LogLevel = CopilotLogLevel.Debug,
        });
        await client.StartAsync();

        logger.LogInformation("Copilot client created for {User}, working directory {Dir}", userEmail, workingDirectory);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients.Values.Where(c => c.IsValueCreated))
            await (await client.Value).DisposeAsync();
    }
}
