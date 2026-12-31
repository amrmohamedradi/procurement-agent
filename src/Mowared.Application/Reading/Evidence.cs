using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mowared.Domain;

namespace Mowared.Application.Reading;

internal enum Support { No, Unsure, Yes }

/// <summary>Checks a value against the words the model says it came from. Plain rules, no AI.</summary>
internal static partial class Evidence
{
    /// <summary>One spelling for letters and digits that people type in different ways.</summary>
    public static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format || c == 'ـ') continue;
            if (char.IsWhiteSpace(c)) { if (result.Length > 0 && result[^1] != ' ') result.Append(' '); continue; }
            result.Append(c switch
            {
                'أ' or 'إ' or 'آ' => 'ا', 'ى' => 'ي', 'ة' => 'ه', '٫' => '.', '٬' or '،' => ',',
                _ when char.IsDigit(c) => (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)),
                _ => char.ToLowerInvariant(c),
            });
        }
        return result.ToString().Trim();
    }

    /// <summary>The quote, normalised, if the message really contains it.</summary>
    public static string? Find(string message, string? quote)
    {
        if (string.IsNullOrWhiteSpace(quote)) return null;
        var normal = Normalize(quote);
        return normal.Length > 0 && Normalize(message).Contains(normal, StringComparison.Ordinal) ? normal : null;
    }

    /// <summary>
    /// The quote and the word before it in the message. The model may quote "شامل الضريبة" out of "غير شامل الضريبة",
    /// and that one word turns the meaning around. If the quote occurs twice, the words before both count.
    /// </summary>
    public static string WithWordBefore(string message, string found) => string.Join(' ',
        Regex.Matches(Normalize(message), $@"(?:[^\s]+ )?[^\s]*{Regex.Escape(found)}").Select(m => m.Value).DefaultIfEmpty(found));

    /// <summary>
    /// Is this number written in the quote? "42 الف ونص" supports 42500. Digits that say something else mean No.
    /// No digits at all ("خمسين الف") means Unsure: keep it, but a person checks.
    /// </summary>
    public static Support Number(string quote, decimal value)
    {
        var written = NumberPattern().Matches(quote).Select(m => m.Value).ToList();
        if (written.Count == 0) return Support.Unsure;
        // 42.500 is forty-two and a half to some people and forty-two thousand five hundred to others.
        if (written.Any(w => AmbiguousPoint().IsMatch(w))) return Support.Unsure;
        var numbers = written.Select(w => decimal.Parse(w.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)).ToList();
        var scales = new List<decimal> { 1 };
        if (Thousand().IsMatch(quote)) scales.Add(1_000);
        if (Million().IsMatch(quote)) scales.Add(1_000_000);
        var parts = new List<decimal> { 0 };
        if (Half().IsMatch(quote)) parts.Add(0.5m);
        if (Quarter().IsMatch(quote)) parts.AddRange([0.25m, -0.25m]);
        foreach (var scale in scales)
        {
            if (numbers.Any(n => parts.Any(p => (n + p) * scale == value))) return Support.Yes;
            if (scale > 1 && numbers.Zip(numbers.Skip(1), (big, small) => big * scale + small).Contains(value)) return Support.Yes;
        }
        if (Piastres().IsMatch(quote) && numbers.Zip(numbers.Skip(1), (pounds, piastres) => pounds + piastres / 100).Contains(value)) return Support.Yes;
        // "42 ونص للطن" is how people say 42,500. Probably right, so keep it and let a person check.
        if (scales.Count == 1 && numbers.Any(n => parts.Any(p => (n + p) * 1_000 == value))) return Support.Unsure;
        return Support.No;
    }

    /// <summary>Same idea for "in N days", where short words such as يومين and tomorrow are normal.</summary>
    public static Support Count(string quote, int value)
    {
        if (CountWords.Any(w => w.Value == value && Regex.IsMatch(quote, $@"(?<!\p{{L}})(?:{w.Words})(?!\p{{L}})"))) return Support.Yes;
        var weeks = Weeks().IsMatch(quote);
        var numbers = NumberPattern().Matches(quote).Select(m => decimal.TryParse(m.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : -1).ToList();
        if (numbers.Count == 0) return Support.Unsure;
        return numbers.Any(n => n == value || (weeks && n * 7 == value)) ? Support.Yes : Support.No;
    }

    private static readonly (int Value, string Words)[] CountWords =
    [
        (0, "النهارده|انهارده|اليوم|today"), (1, "بكره|غدا|tomorrow|يوم واحد|one day"), (2, "بعد بكره|بعد غد|يومين|two days"),
        (3, "(?:تلات|ثلاث|تلت)ه? (?:ايام|تيام)|three days"), (4, "اربعه? (?:ايام|تيام)|four days"), (5, "خمسه? (?:ايام|تيام)|five days"),
        (7, "(?:ل|خلال |لمده )?اسبوع|(?:a|one) week"), (14, "اسبوعين|two weeks"), (24, "24 ساعه|يوم كامل"),
    ];

    /// <summary>"Not included" words win, because "غير شامل" also contains "شامل".</summary>
    public static Support Vat(string quote, bool included)
    {
        if (!Tax().IsMatch(quote)) return Support.No;
        if (TaxExtra().IsMatch(quote)) return included ? Support.No : Support.Yes;
        if (TaxIncluded().IsMatch(quote)) return included ? Support.Yes : Support.No;
        return Support.Unsure;
    }

    public static bool NamesUnit(string quote, Unit unit) => Regex.IsMatch(quote, unit switch
    {
        Unit.Tonne => @"طن|اطنان|(?<!\p{L})(?:ton|tonne|mt|tn)", Unit.Kilogram => "كيلو|كجم|كغ|kg|kilo",
        Unit.CementBag50Kg => "شيكار|شكار|شكاير|شكاره|bag|shikara|shekara", Unit.ThousandPieces => @"الف|الاف|1000|thousand|(?<!\p{L})alf|\dk",
        Unit.CubicMetre => "متر|مكعب|م3|m3|cubic|metre|meter|cbm", Unit.Piece => "قطع|طوب|حته|واحده|piece|brick|each|pcs", _ => "(?!)",
    });

    public static bool NamesDay(string quote, DayOfWeek day) => Regex.IsMatch(quote, day switch
    {
        DayOfWeek.Sunday => "الاحد|الحد|sun|el ?7ad", DayOfWeek.Monday => "الاتنين|الاثنين|mon|etnen|etnein", DayOfWeek.Tuesday => "التلات|الثلاث|tue|talat",
        DayOfWeek.Wednesday => "الاربع|wed|arba3", DayOfWeek.Thursday => "الخميس|thu|khamis|5amis", DayOfWeek.Friday => "الجمعه|fri|gom3a", _ => "السبت|sat|sabt",
    });

    /// <summary>A written month name decides. Only without one can the month be a number, as in 15/1.</summary>
    public static bool NamesMonth(string quote, int month) =>
        Months.Any(m => Regex.IsMatch(quote, m)) ? Regex.IsMatch(quote, Months[month - 1]) : Regex.IsMatch(quote, $@"(?<!\d)0?{month}(?!\d)");

    private static readonly string[] Months =
    [
        "يناير|jan", "فبراير|feb", "مارس|mar", "ابريل|apr", "مايو|may", "يونيو|يونيه|jun", "يوليو|يوليه|jul", "اغسطس|aug", "سبتمبر|sep", "اكتوبر|oct", "نوفمبر|nov", "ديسمبر|dec",
    ];

    public static bool SaysFree(string quote) => Free().IsMatch(quote) && !NotFree().IsMatch(quote);
    public static bool MentionsHours(string quote) => Hours().IsMatch(quote);
    public static bool WorkingDays(string quote) => Working().IsMatch(quote);

    public static bool NamesCurrency(string quote, string currency) => Regex.IsMatch(quote, currency switch
    {
        "EGP" => @"جني|(?<!\p{L})ج(?!\p{L})|ج\.? ?م(?!\p{L})|egp|(?<!\p{L})l\.?e(?!\p{L})|pound|geneh|gneh|gnih",
        "USD" => @"دولار|\$|usd|dollar", "EUR" => @"يورو|€|eur", "SAR" => @"ريال|sar", "AED" => @"درهم|aed", _ => "(?!)",
    });

    [GeneratedRegex(@"\d+(?:,\d{3})*(?:\.\d+)?")] private static partial Regex NumberPattern();
    [GeneratedRegex(@"^\d{1,3}\.\d{3}$")] private static partial Regex AmbiguousPoint();
    [GeneratedRegex(@"الف|الاف|\dk\b|thousand|\d ?alf")] private static partial Regex Thousand();
    [GeneratedRegex(@"قرش|قروش|piast")] private static partial Regex Piastres();
    [GeneratedRegex(@"مليون|million")] private static partial Regex Million();
    [GeneratedRegex(@"نص|نصف|half")] private static partial Regex Half();
    [GeneratedRegex(@"ربع|quarter")] private static partial Regex Quarter();
    [GeneratedRegex(@"اسبوع|اسابيع|week")] private static partial Regex Weeks();
    [GeneratedRegex(@"ضريب|ض\.? ?ق|قيمه مضافه|القيمه المضافه|vat|tax|dareba|dariba")] private static partial Regex Tax();
    [GeneratedRegex(@"غير|بدون|مش|لا يشمل|لا تشمل|ما ?يشمل|قبل|\+|زائد|يضاف|تضاف|مضاف(?! ?ه)|علاوه|exclu|without|not incl|before|plus|extra|excl|mesh|msh|men gheir")] private static partial Regex TaxExtra();
    [GeneratedRegex(@"شامل|يشمل|بالضريب|incl|with|shamel")] private static partial Regex TaxIncluded();
    [GeneratedRegex(@"مجان|بلاش|علينا|علي حسابنا|شامل|من غير (?:مصاريف|تكلفه)|بدون (?:مصاريف|تكلفه)|واصل|تسليم (?:ال)?موقع|3a?lena|magan|balash|free|includ|on us|no charge|delivered|(?<!\d)0(?!\d)")] private static partial Regex Free();
    [GeneratedRegex(@"(?<!من )غير|(?<!\p{L})مش(?!\p{L})|لا يشمل|لا تشمل|(?<!\p{L})not(?!\p{L})|exclu|excl\.")] private static partial Regex NotFree();
    [GeneratedRegex(@"ساع|hour|\d ?hrs?|\d ?h(?!\p{L})")] private static partial Regex Hours();
    [GeneratedRegex(@"ايام عمل|يوم عمل|working|business")] private static partial Regex Working();
}
