using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using PluginDir.Models;
using PluginDir.Services;

namespace PluginDir.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController(CopilotChatService chatService) : ControllerBase
{
    /// <summary>Streams the reply as Server-Sent Events: session, delta, agent, skill, tool, error, done.</summary>
    [HttpPost]
    public async Task Chat(
        [FromHeader(Name = "X-User-Email")] string userEmail,
        [FromHeader(Name = "X-GitHub-Token")] string gitHubToken,
        [FromBody] ChatRequest request,
        CancellationToken cancellationToken)
    {
        Response.ContentType = "text/event-stream";

        try
        {
            await foreach (var evt in chatService.ChatAsync(userEmail, gitHubToken, request, cancellationToken))
                await WriteEventAsync(evt);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            await WriteEventAsync(new StreamEvent("error", new { message = ex.Message }));
        }
    }

    private async Task WriteEventAsync(StreamEvent evt)
    {
        await Response.WriteAsync($"event: {evt.Type}\ndata: {JsonSerializer.Serialize(evt.Data)}\n\n");
        await Response.Body.FlushAsync();
    }
}
