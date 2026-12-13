namespace PluginDir.Models;

public sealed record ChatRequest(string? SessionId, string Message);
public sealed record StreamEvent(string Type, object Data);
