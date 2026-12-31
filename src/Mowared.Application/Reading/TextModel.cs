using System.Text.Json.Nodes;

namespace Mowared.Application.Reading;

/// <param name="Complete">False if the model stopped early, for example at its length limit.</param>
public sealed record ModelReply(string Text, int InputTokens, int OutputTokens, bool Complete = true);

/// <summary>A language model that answers with JSON. Gemini in the app, a fake or saved replies in tests.</summary>
public interface ITextModel
{
    string Name { get; }
    /// <summary>What the call would cost in USD on the paid tier.</summary>
    decimal EstimateCost(int inputTokens, int outputTokens);
    Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken);
}

/// <summary>The model did not answer, or not with something usable. A person has to type the quote.</summary>
public sealed class ModelUnavailableException(string message, Exception? inner = null, ModelUsage? usage = null) : Exception(message, inner)
{
    /// <summary>What was spent, if the model did answer.</summary>
    public ModelUsage? Usage => usage;
}
