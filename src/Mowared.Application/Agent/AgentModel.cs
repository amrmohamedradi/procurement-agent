using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mowared.Application.Agent;

public sealed record AgentTool(string Name, string Description, JsonNode? Parameters = null);
public sealed record ToolCall(string? Id, string Name, JsonElement Arguments);
public sealed record ToolResult(ToolCall Call, JsonNode Result);

/// <summary>One answer of the model. Raw is sent back unchanged, because Gemini needs its own notes to continue.</summary>
public sealed record AgentTurn(IReadOnlyList<ToolCall> Calls, JsonNode Raw, int InputTokens, int OutputTokens);
public sealed record AgentStep(AgentTurn Turn, IReadOnlyList<ToolResult> Results);

/// <summary>A model that chooses which tool to use next. It only asks: our code decides whether to do it.</summary>
public interface IAgentModel
{
    string Name { get; }
    decimal EstimateCost(int inputTokens, int outputTokens);
    Task<AgentTurn> NextAsync(string instructions, string task, IReadOnlyList<AgentStep> history, IReadOnlyList<AgentTool> tools, CancellationToken cancellationToken);
}
