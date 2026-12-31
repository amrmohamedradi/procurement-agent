using Microsoft.Extensions.Configuration;
using Mowared.Application.Reading;
using Mowared.Evaluation;

// Usage: dotnet run --project tools/Mowared.Evaluation -- <model> [tune|all] [seconds between calls]
// Asks the real model once per message and twice per file, saves the replies and prints how many fields were right.
Console.OutputEncoding = System.Text.Encoding.UTF8;
var name = args.ElementAtOrDefault(0) ?? "gemini-3.5-flash-lite";
var onlyTune = args.ElementAtOrDefault(1) == "tune";
var pause = TimeSpan.FromSeconds(double.Parse(args.ElementAtOrDefault(2) ?? "4.5"));
var folder = Path.Combine(Directory.GetCurrentDirectory(), "tools", "Mowared.Evaluation");
if (!File.Exists(Path.Combine(folder, "quotes.json"))) { Console.Error.WriteLine("Run this from the root of the repository."); return 1; }

var key = new ConfigurationBuilder().AddUserSecrets<SavedModel>().Build()["Gemini:ApiKey"];
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
var model = new SavedModel(folder, name, new GeminiModel(http, new GeminiOptions { ApiKey = key, Model = name }), pause);

var examples = QuoteSet.Load(folder).Where(e => !onlyTune || e.Set == "tune").ToList();
var outcomes = (await QuoteSet.MeasureAsync(model, examples)).ToList();
if (!onlyTune) outcomes.AddRange(await QuoteSet.MeasureFilesAsync(model, folder, examples));
if (model.Failures > 0) Console.WriteLine($"{model.Failures} calls got no answer from Gemini and count as wrong. Run again to fill them in.");
if (!onlyTune) model.RemoveUnused();

foreach (var set in outcomes.GroupBy(o => o.Example.Set))
{
    Console.WriteLine($"\n{name}, {set.Key}: {set.Select(o => o.Example.Id).Distinct().Count()} messages, {Share(set)} of all fields right");
    foreach (var field in set.GroupBy(o => o.Field)) Console.WriteLine($"  {field.Key,-17}{Share(field)}");
    Console.WriteLine($"  Wrong and not flagged for a person: {set.Count(o => !o.Right && !o.Flagged)}. Right but flagged: {set.Count(o => o.Right && o.Flagged)}");
    // Details of the held-out messages stay hidden, or we would start tuning to them.
    if (set.Key == "tune" || args.Contains("--details"))
        foreach (var o in set.Where(o => !o.Right)) Console.WriteLine($"  {o.Example.Id} {o.Field}: wanted '{o.Wanted}', got '{o.Got}'{(o.Flagged ? " (flagged)" : "")}");
}
var times = model.Replies.Select(r => r.Milliseconds).Order().ToList();
Console.WriteLine($"\nTypical answer: {times[times.Count / 2]} ms, {model.Replies.Average(r => r.InputTokens):0} tokens in, {model.Replies.Average(r => r.OutputTokens):0} out.");
return 0;

static string Share(IEnumerable<Outcome> outcomes) => $"{outcomes.Count(o => o.Right)}/{outcomes.Count()} ({outcomes.Average(o => o.Right ? 100.0 : 0):0.0}%)";
