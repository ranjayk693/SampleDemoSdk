using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using GitHub.Copilot;
using GitHub.Copilot.Rpc;
using PluginDir.Models;

namespace PluginDir.Services;

public sealed class CopilotChatService(
    CopilotClientProvider clientProvider,
    ILogger<CopilotChatService> logger)
{
    private string PluginDirectory => Path.Combine(AppContext.BaseDirectory, "PluginDir", "health-records");

    public async IAsyncEnumerable<StreamEvent> ChatAsync(
        string userEmail, string gitHubToken, ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var client = await clientProvider.GetClientAsync(userEmail, gitHubToken);
        var userDirectory = clientProvider.GetUserDirectory(userEmail);

        // New session on the first message, resume it on the following ones.
        var isNewSession = string.IsNullOrWhiteSpace(request.SessionId);
        await using var session = isNewSession
            ? await client.CreateSessionAsync(Configure(new SessionConfig(), userDirectory))
            : await client.ResumeSessionAsync(request.SessionId!,Configure(new ResumeSessionConfig(), userDirectory));

        await LogLoadedPluginAsync(session, cancellationToken);
        yield return new StreamEvent("session", new { sessionId = session.SessionId });

        var events = Channel.CreateUnbounded<StreamEvent>();
        using var subscription = session.On<SessionEvent>(evt => OnSessionEvent(evt, events.Writer));

        // Instructions go with the first user message; a resumed session already has them in its history.
        var prompt = isNewSession
            ? $"{File.ReadAllText(Path.Combine(PluginDirectory, "instructions", "health-records.instructions.md"))}\n\n## User message\n{request.Message}"
            : request.Message;

        await session.SendAsync(new MessageOptions { Prompt = prompt });

        await foreach (var evt in events.Reader.ReadAllAsync(cancellationToken))
            yield return evt;
    }

    /// <summary>Same settings for create and resume.</summary>
    private T Configure<T>(T config, string userDirectory) where T : SessionConfigBase
    {
        config.Model = "claude-sonnet-4.5";
        config.Agent = "orchestrator";
        config.Streaming = true;
        config.WorkingDirectory = userDirectory;
        config.Tools = HealthRecordTools.Build(userDirectory);
        config.AvailableTools = [.. HealthRecordTools.Names, "skill", "task", "view"];
        config.PluginDirectories = [PluginDirectory];
        config.EnableSkills = true;
        config.OnPermissionRequest = PermissionHandler.ApproveAll;
        config.OnEvent = evt =>
        {
            if (evt is SessionSkillsLoadedEvent skills)
                logger.LogInformation("Skills loaded: {Skills}", string.Join(", ", skills.Data.Skills?.Select(s => s.Name) ?? []));
            if (evt is SessionCustomAgentsUpdatedEvent agents)
                logger.LogInformation("Agents loaded: {Agents}", string.Join(", ", agents.Data.Agents?.Select(a => a.Name) ?? []));
        };
        return config;
    }

    /// <summary>After create/resume: log what the session loaded from the plugin directory.</summary>
    private async Task LogLoadedPluginAsync(CopilotSession session, CancellationToken ct)
    {
        try
        {
            var plugins = await session.Rpc.Plugins.ListAsync(ct);
            var agents = await session.Rpc.Agent.ListAsync(new SessionAgentListRequest { IncludeBuiltInAgents = false }, ct);
            var skills = await session.Rpc.Skills.ListAsync(ct);
            var currentAgent = await session.Rpc.Agent.GetCurrentAsync(ct);

            logger.LogInformation("Session {SessionId} plugins: {Plugins}", session.SessionId, JsonSerializer.Serialize(plugins));
            logger.LogInformation("Session {SessionId} agents: {Agents}", session.SessionId, JsonSerializer.Serialize(agents));
            logger.LogInformation("Session {SessionId} main agent: {Agent}", session.SessionId, JsonSerializer.Serialize(currentAgent));
            logger.LogInformation("Session {SessionId} skills: {Skills}", session.SessionId, JsonSerializer.Serialize(skills));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read plugin state for session {SessionId}", session.SessionId);
        }
    }

    /// <summary>Turns session events into stream events and logs agent/skill/tool use at runtime.</summary>
    private void OnSessionEvent(SessionEvent evt, ChannelWriter<StreamEvent> writer)
    {
        switch (evt)
        {
            // Only the orchestrator's text is streamed; subagent text has a ParentToolCallId.
            case AssistantMessageDeltaEvent delta when delta.Data.ParentToolCallId is null:
                writer.TryWrite(new StreamEvent("delta", new { content = delta.Data.DeltaContent }));
                break;

            case SubagentSelectedEvent agent:
                logger.LogInformation("Agent selected: {Agent}", agent.Data.AgentName);
                writer.TryWrite(new StreamEvent("agent", new { name = agent.Data.AgentName, status = "selected" }));
                break;

            case SubagentStartedEvent started:
                logger.LogInformation("Orchestrator delegated to subagent: {Agent}", started.Data.AgentName);
                writer.TryWrite(new StreamEvent("agent", new { name = started.Data.AgentName, status = "started" }));
                break;

            case SubagentCompletedEvent completed:
                logger.LogInformation("Subagent completed: {Agent}, tool calls {ToolCalls}", completed.Data.AgentName, completed.Data.TotalToolCalls);
                writer.TryWrite(new StreamEvent("agent", new { name = completed.Data.AgentName, status = "completed" }));
                break;

            case SubagentFailedEvent failed:
                logger.LogWarning("Subagent failed: {Agent}, error {Error}", failed.Data.AgentName, failed.Data.Error);
                writer.TryWrite(new StreamEvent("agent", new { name = failed.Data.AgentName, status = "failed" }));
                break;

            case SkillInvokedEvent skill:
                logger.LogInformation("Skill invoked: {Skill}", skill.Data.Name);
                writer.TryWrite(new StreamEvent("skill", new { name = skill.Data.Name }));
                break;

            case ToolExecutionStartEvent tool:
                logger.LogInformation("Tool called: {Tool}", tool.Data.ToolName);
                writer.TryWrite(new StreamEvent("tool", new { name = tool.Data.ToolName }));
                break;

            case SessionErrorEvent error:
                logger.LogError("Session error: {Message}", error.Data.Message);
                writer.TryWrite(new StreamEvent("error", new { message = error.Data.Message }));
                writer.TryComplete();
                break;

            case SessionIdleEvent:
                writer.TryWrite(new StreamEvent("done", new { }));
                writer.TryComplete();
                break;
        }
    }
}
