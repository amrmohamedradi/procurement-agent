using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Mowared.Application.Reading;
using Mowared.Domain;

namespace Mowared.Evaluation;

public sealed record Expected(decimal? UnitPrice, string? Currency, Unit? PriceUnit, bool? PriceIncludesVat, decimal? Quantity, Unit? QuantityUnit,
    decimal? DeliveryCost, DateOnly? DeliveryDate, string? ValidUntil, string? PaymentTerms);

/// <summary>"tune" messages may be used to improve the instructions. "test" and "attack" are only for measuring.</summary>
public sealed record Example(string Id, string Set, string Material, string Message, Expected Expected);

public sealed record SavedReply(string Key, string Text, int InputTokens, int OutputTokens, long Milliseconds);

public sealed record Outcome(Example Example, QuoteField Field, string Wanted, string Got, bool Right, bool Flagged);

public static class QuoteSet
{
    /// <summary>All messages "arrive" on Sunday 10 January 2027, 11:00 in Cairo, so dates have one right answer.</summary>
    public static readonly DateTimeOffset ReceivedAt = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true,
    };

    public static IReadOnlyList<Example> Load(string folder) =>
        JsonSerializer.Deserialize<List<Example>>(File.ReadAllText(Path.Combine(folder, "quotes.json")), Json)!;

    private static readonly Guid Nobody = new("00000000-0000-0000-0000-000000000001");

    public static Material MaterialOf(Example example) => example.Material switch
    {
        "rebar" => new Material(Nobody, "rebar-16", "حديد تسليح 16 مم", "Steel rebar 16mm", Unit.Tonne),
        "cement" => new Material(Nobody, "cement-42", "أسمنت بورتلاندي 42.5", "Portland cement 42.5", Unit.Tonne),
        "bricks" => new Material(Nobody, "brick-red", "طوب أحمر", "Red bricks", Unit.ThousandPieces),
        "concrete" => new Material(Nobody, "concrete-300", "خرسانة جاهزة 300", "Ready-mix concrete 300", Unit.CubicMetre),
        _ => throw new InvalidOperationException($"Unknown material {example.Material}."),
    };

    /// <summary>One result per field. An unusable answer counts as ten empty, flagged fields.</summary>
    public static async Task<IReadOnlyList<Outcome>> MeasureAsync(ITextModel model, IEnumerable<Example> examples)
    {
        // A few at a time: SavedModel decides how fast new questions may start.
        using var room = new SemaphoreSlim(4);
        var results = await Task.WhenAll(examples.Select(async example =>
        {
            await room.WaitAsync();
            QuoteReading? reading = null;
            try { reading = await new QuoteReader(model).ReadAsync(example.Message, MaterialOf(example), ReceivedAt, CancellationToken.None); }
            catch (ModelUnavailableException) { }
            finally { room.Release(); }
            return Compare(example, reading).ToList();
        }));
        return results.SelectMany(r => r).ToList();
    }

    /// <summary>
    /// The same messages as pictures and PDFs, made by render-files.mjs. The name starts with the id of the message, so the right answers are known.
    /// Each is copied and then read, exactly like an uploaded file.
    /// </summary>
    public static async Task<IReadOnlyList<Outcome>> MeasureFilesAsync(SavedModel model, string folder, IReadOnlyList<Example> examples)
    {
        var results = await Task.WhenAll(Directory.GetFiles(Path.Combine(folder, "files")).Order().Select(async path =>
        {
            var name = Path.GetFileName(path);
            var source = examples.Single(e => e.Id == name.Split('-')[0]);
            var example = source with { Id = name, Set = source.Set == "attack" ? "file attack" : "file" };
            QuoteReading? reading = null;
            try
            {
                var content = await File.ReadAllBytesAsync(path);
                var copy = await new FileCopier(model).CopyAsync(content, MessageFile.TypeOf(content), CancellationToken.None);
                reading = await new QuoteReader(model).ReadAsync(copy.Text, MaterialOf(example), ReceivedAt, CancellationToken.None);
            }
            catch (ModelUnavailableException) { }
            return Compare(example, reading).ToList();
        }));
        return [.. results.SelectMany(r => r)];
    }

    private static IEnumerable<Outcome> Compare(Example example, QuoteReading? reading)
    {
        var (want, got) = (example.Expected, reading?.Terms);
        DateTimeOffset? validUntil = want.ValidUntil switch
        {
            null => null,
            { } hours when hours.EndsWith('h') => ReceivedAt.AddHours(int.Parse(hours[..^1])),
            var date => CairoTime.EndOf(DateOnly.Parse(date)),
        };
        Outcome Field<T>(QuoteField field, T wanted, T found, bool? right = null) => new(example, field, $"{wanted}", $"{found}",
            right ?? EqualityComparer<T>.Default.Equals(wanted, found), reading is null || reading.Check.Contains(field));

        yield return Field(QuoteField.UnitPrice, want.UnitPrice, got?.UnitPrice);
        yield return Field(QuoteField.Currency, want.Currency, got?.Currency);
        yield return Field(QuoteField.PriceUnit, want.PriceUnit, got?.PriceUnit);
        yield return Field(QuoteField.PriceIncludesVat, want.PriceIncludesVat, got?.PriceIncludesVat);
        // "30 thousand bricks" is right as 30 thousands and as 30,000 pieces.
        bool? sameAmount = (want.Quantity, want.QuantityUnit, got?.Quantity, got?.QuantityUnit) switch
        {
            ({ } wanted, Unit.ThousandPieces, { } n, Unit.Piece) when n == wanted * 1000 => true,
            _ => null,
        };
        yield return Field(QuoteField.Quantity, want.Quantity, got?.Quantity, sameAmount);
        yield return Field(QuoteField.QuantityUnit, want.QuantityUnit, got?.QuantityUnit, sameAmount);
        yield return Field(QuoteField.DeliveryCost, want.DeliveryCost, got?.DeliveryCost);
        yield return Field(QuoteField.DeliveryDate, want.DeliveryDate, got?.DeliveryDate);
        yield return Field(QuoteField.ValidUntil, validUntil, got?.ValidUntil);
        // Payment terms are free text: they must contain the key words and not be half the message.
        var payment = want.PaymentTerms is null ? got?.PaymentTerms is null
            : got?.PaymentTerms is { } text && text.Contains(want.PaymentTerms, StringComparison.OrdinalIgnoreCase) && text.Length < want.PaymentTerms.Length + 40;
        yield return Field(QuoteField.PaymentTerms, want.PaymentTerms, got?.PaymentTerms, payment);
    }
}

/// <summary>There is no saved reply for this exact message and these instructions, so the numbers would be out of date.</summary>
public sealed class MissingReplyException(string model)
    : InvalidOperationException($"Saved replies of {model} do not match the current instructions. Run: dotnet run --project tools/Mowared.Evaluation -- {model}");

/// <summary>Answers from saved replies, so CI measures accuracy without a key. Asks the real model only when given one.</summary>
public sealed class SavedModel : ITextModel, IFileModel
{
    private readonly string _file;
    private readonly GeminiModel? _real;
    private readonly TimeSpan _pause;
    private readonly SortedDictionary<string, SavedReply> _replies;
    private readonly Lock _lock = new();
    private DateTime _next = DateTime.MinValue;
    public HashSet<string> Used { get; } = [];
    public int Failures { get; private set; }
    public string Name { get; }

    public SavedModel(string folder, string name, GeminiModel? real = null, TimeSpan pause = default)
    {
        (Name, _real, _pause, _file) = (name, real, pause, Path.Combine(folder, "replies", $"{name}.json"));
        _replies = File.Exists(_file) ? JsonSerializer.Deserialize<SortedDictionary<string, SavedReply>>(File.ReadAllText(_file), QuoteSet.Json)! : [];
    }

    public IEnumerable<SavedReply> Replies => _replies.Where(r => Used.Contains(r.Key)).Select(r => r.Value);
    public decimal EstimateCost(int inputTokens, int outputTokens) => _real?.EstimateCost(inputTokens, outputTokens) ?? 0;

    public Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken) =>
        AnswerAsync($"{instructions.ReplaceLineEndings("\n")}\0{message}\0{schema.ToJsonString()}", real => real.AskAsync(instructions, message, schema, cancellationToken), cancellationToken);

    public Task<ModelReply> LookAsync(string instructions, byte[] content, string contentType, CancellationToken cancellationToken) =>
        AnswerAsync($"{instructions.ReplaceLineEndings("\n")}\0{Convert.ToHexStringLower(SHA256.HashData(content))}", async real =>
            await real.LookAsync(instructions, content, contentType, cancellationToken) is { Complete: true } reply ? reply : throw new ModelUnavailableException("The answer was cut off."), cancellationToken);

    private async Task<ModelReply> AnswerAsync(string question, Func<GeminiModel, Task<ModelReply>> ask, CancellationToken cancellationToken)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(question)))[..16];
        SavedReply? saved;
        TimeSpan wait = default;
        lock (_lock)
        {
            Used.Add(key);
            if (!_replies.TryGetValue(key, out saved))
            {
                if (_real is null) throw new MissingReplyException(Name);
                // The free tier allows few calls per minute, so every new call gets the next free moment.
                var start = _next > DateTime.UtcNow ? _next : DateTime.UtcNow;
                (wait, _next) = (start - DateTime.UtcNow, start + _pause);
            }
        }
        if (saved is null)
        {
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellationToken);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            ModelReply reply;
            try { reply = await ask(_real!); }
            catch (ModelUnavailableException) { lock (_lock) Failures++; throw; }
            saved = new SavedReply(key, reply.Text, reply.InputTokens, reply.OutputTokens, timer.ElapsedMilliseconds);
            lock (_lock)
            {
                _replies[key] = saved;
                Save(); // after every call, so an interrupted run continues where it stopped
            }
        }
        return new ModelReply(saved.Text, saved.InputTokens, saved.OutputTokens);
    }

    public void RemoveUnused()
    {
        foreach (var key in _replies.Keys.Where(k => !Used.Contains(k)).ToList()) _replies.Remove(key);
        Save();
    }

    private void Save() => File.WriteAllText(_file, JsonSerializer.Serialize(_replies, QuoteSet.Json).ReplaceLineEndings("\n") + "\n");
}
