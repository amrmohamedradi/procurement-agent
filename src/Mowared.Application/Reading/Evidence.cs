using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mowared.Domain;

namespace Mowared.Application.Reading;

internal enum Support { No, Unsure, Yes }

/// <summary>
/// Checks a value against the words the model says it came from. Plain rules, no AI. The model may quote too little,
/// such as 42 out of "42 الف", so every check reads the words around the quote in the message itself.
/// </summary>
internal sealed partial class Evidence
{
    private readonly string _lines; // normalised, and a new line is still a new line
    private readonly string _text;  // the same, but on one line, so positions match

    public Evidence(string message) => _text = (_lines = Normalize(message, keepLines: true)).Replace('\n', ' ');

    /// <summary>One spelling for letters and digits that people type in different ways.</summary>
    private static string Normalize(string text, bool keepLines = false)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKC).Trim())
        {
            if (char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format || c == 'ـ') continue;
            if (char.IsWhiteSpace(c))
            {
                var space = keepLines && c == '\n' ? '\n' : ' ';
                if (result.Length > 0 && result[^1] is ' ' or '\n') { if (space == '\n') result[^1] = space; }
                else result.Append(space);
                continue;
            }
            result.Append(c switch
            {
                'أ' or 'إ' or 'آ' => 'ا', 'ى' => 'ي', 'ة' => 'ه', '٫' => '.', '٬' or '،' => ',',
                _ when char.IsDigit(c) => (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)),
                _ => char.ToLowerInvariant(c),
            });
        }
        return result.ToString();
    }

    // ---- Where the quote is in the message ----

    /// <summary>The quote, normalised, if the message really contains it. Half a number is not a quote.</summary>
    public string? Find(string? quote)
    {
        if (string.IsNullOrWhiteSpace(quote)) return null;
        var normal = Normalize(quote);
        return normal.Length > 0 && Places(normal).Count > 0 ? normal : null;
    }

    private List<int> Places(string found)
    {
        var places = new List<int>();
        for (var i = _text.IndexOf(found, StringComparison.Ordinal); i >= 0; i = _text.IndexOf(found, i + 1, StringComparison.Ordinal))
            if (!InsideNumber(i) && !InsideNumber(i + found.Length)) places.Add(i);
        return places;
    }

    /// <summary>Is this position between two digits, or next to the comma or point of one number?</summary>
    private bool InsideNumber(int i) =>
        i > 0 && i < _text.Length && (Digit(i - 1) && Digit(i) || Digit(i - 1) && _text[i] is '.' or ',' && Digit(i + 1) || Digit(i - 2) && _text[i - 1] is '.' or ',' && Digit(i));

    private bool Digit(int i) => i >= 0 && i < _text.Length && char.IsAsciiDigit(_text[i]);

    /// <summary>The start and end of the sentence part around a position. "النقل علينا، الطن 42000" has two parts.</summary>
    private (int Start, int End) Part(int from, int to)
    {
        while (from > 0 && !Ends(from - 1)) from--;
        while (to < _text.Length && !Ends(to)) to++;
        return (from, to);

        bool Ends(int i) => _lines[i] is '\n' or ';' or '؛' or '?' or '؟' or '!' or '|'
            || _lines[i] == ',' && !(Digit(i - 1) && Digit(i + 1))
            || _lines[i] == '.' && (i + 1 == _lines.Length || _lines[i + 1] is ' ' or '\n');
    }

    /// <summary>The quote with up to this many words before and after it, without leaving its part of the sentence.</summary>
    private string Around(string found, int before, int after) => string.Join(" , ", Places(found).Select(i =>
    {
        var (start, end) = Part(i, i + found.Length);
        return Regex.Match(_text[start..i], $"(?:[^ ]+ ){{0,{before}}}[^ ]*$").Value + found + Regex.Match(_text[(i + found.Length)..end], $"^[^ ]*(?: [^ ]+){{0,{after}}}").Value;
    }));

    /// <summary>One answer for a quote that occurs more than once: they must agree.</summary>
    private static Support Agree(IReadOnlyCollection<Support> answers) =>
        answers.Count == 0 || answers.All(a => a == Support.No) ? Support.No : answers.All(a => a == Support.Yes) ? Support.Yes : Support.Unsure;

    // ---- Numbers ----

    /// <summary>
    /// Is this number written in the quote? "42 الف ونص" supports 42500 and nothing else. No digits at all ("خمسين الف")
    /// means Unsure: keep it, but a person checks. With inThousands, "20 الف" means 20.
    /// </summary>
    public Support Number(string found, decimal value, bool inThousands = false) => Agree([.. Places(found).Select(i => Number(i, i + found.Length, value, inThousands))]);

    private Support Number(int start, int end, decimal value, bool inThousands)
    {
        var numbers = NumbersIn(start, end);
        // Digits that belong to a longer number, such as 300 in "42 الف و 300", say nothing on their own.
        if (numbers.Count == 0) return _text[start..end].Any(char.IsAsciiDigit) ? Support.No : Support.Unsure;
        return numbers.Max(n => Amount(n, value, inThousands));
    }

    private List<Match> NumbersIn(int start, int end) => [.. Amounts().Matches(_text).Where(n => n.Index >= start && n.Index < end)];

    private Support Amount(Match n, decimal value, bool inThousands)
    {
        if (!TryRead(n.Groups["n"], out var number)) return Support.No;
        var (before, after) = (_text[..n.Index], _text[(n.Index + n.Length)..]);
        // 300 in "42 الف و 300", 25 in "42 جنيه و 25 قرش", a date, a percentage or a time is not an amount of its own.
        if (TailOfANumber().IsMatch(before) || NotAnAmount().IsMatch(after)) return Support.No;

        decimal? scale = n.Groups["k"].Success ? 1_000 : n.Groups["m"].Success ? 1_000_000 : null;
        var part = n.Groups["half"].Success ? 0.5m : n.Groups["quarter"].Success ? 0.25m : n.Groups["less"].Success ? -0.25m : 0;
        var whole = number;
        var sure = true;
        if (n.Groups["pt"].Success)
        {
            if (!TryRead(n.Groups["pt"], out var piastres)) return Support.No;
            whole += piastres / 100;
        }
        else if (scale is { } by)
        {
            if (number > 1_000_000) return Support.No;
            var divide = inThousands && by == 1_000;
            whole = (number + part) * (divide ? 1 : by);
            if (n.Groups["rest"].Success && TryRead(n.Groups["rest"], out var rest))
            {
                if (value == whole) sure = false; // probably cut short
                else whole += (n.Groups["restk"].Success ? rest * 1_000 : rest) / (divide ? 1_000 : 1);
            }
        }
        else if (part != 0)
        {
            // "42 ونص للطن" is how people say 42,500, but it can also be forty-two and a half.
            whole = value == number + part ? value : (number + part) * 1_000;
            sure = false;
        }
        else if (AmbiguousPoint().IsMatch(n.Groups["n"].Value))
        {
            // 42.500 is forty-two and a half to some people and forty-two thousand five hundred to others.
            whole = value == number ? value : number * 1_000;
            sure = false;
        }
        if (whole != value) return Support.No;
        return sure && !RangeBefore().IsMatch(before) && !RangeAfter().IsMatch(after) ? Support.Yes : Support.Unsure;
    }

    private static bool TryRead(Group digits, out decimal number) =>
        decimal.TryParse(digits.Value.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);

    // ---- Transport ----

    /// <summary>
    /// A charge needs a word about transport in front of the amount or right behind it. A price per tonne is refused,
    /// because we store one amount for the order. "Per trip" is unsure: nobody said how many trips.
    /// </summary>
    public Support DeliveryCharge(string found, decimal cost) => Agree([.. Places(found).Select(i =>
    {
        var support = Number(i, i + found.Length, cost, false);
        if (support == Support.No || NumbersIn(i, i + found.Length).FirstOrDefault(n => Amount(n, cost, false) == support) is not { } number) return Support.No;
        var (start, end) = Part(number.Index, number.Index + number.Length);
        var before = Transport().Matches(_text[start..number.Index]).LastOrDefault();
        if (before is null && !TransportSoon().IsMatch(_text[(number.Index + number.Length)..end])) return Support.No;
        var words = _text[(before is null ? number.Index : start + before.Index)..end];
        // "شامل النقل 43000" is the price with transport, not a charge.
        if (before is not null && Free().IsMatch(Regex.Match(_text[start..(start + before.Index)], "[^ ]* ?[^ ]*$").Value)) return Support.No;
        if (PerUnit().IsMatch(words) || Price().IsMatch(words) || Free().IsMatch(words)) return Support.No;
        return PerTrip().IsMatch(words) && !WholeOrder().IsMatch(words) ? Support.Unsure : support;
    })]);

    public Support FreeDelivery(string found)
    {
        var near = Around(found, 1, 0);
        if (!Free().IsMatch(near) || !(Transport().IsMatch(near) || ToSite().IsMatch(near)) || NotFree().IsMatch(near)) return Support.No;
        if (BuyerPays().IsMatch(Around(found, 0, 2))) return Support.No;
        return NotFree().IsMatch(Around(found, 3, 0)) ? Support.Unsure : Support.Yes;
    }

    // ---- VAT ----

    /// <summary>"Not included" words win, because "غير شامل" also contains "شامل".</summary>
    public Support Vat(string found, bool included)
    {
        var near = Around(found, 1, 0);
        if (!Tax().IsMatch(near)) return Support.No;
        if (TaxExtra().IsMatch(near)) return included ? Support.No : Support.Yes;
        if (!TaxIncluded().IsMatch(near)) return Support.Unsure;
        if (!included) return Support.No;
        return TaxExtra().IsMatch(Around(found, 3, 0)) ? Support.Unsure : Support.Yes;
    }

    // ---- Time ----

    /// <summary>Is "in N days" written in the quote? Three weeks are 21 days, and never 3.</summary>
    public Support Days(string found, int days) => Agree([.. Places(found).Select(i => Count(i, i + found.Length, days, CountedDays, n =>
    {
        var after = _text[(n.Index + n.Length)..];
        if (Months().IsMatch(after)) return null;
        return HoursNext().IsMatch(after) ? 1 / 24m : WeeksNext().IsMatch(after) ? 7 : 1;
    }))]);

    public Support Hours(string found, int hours) => Agree([.. Places(found).Select(i => Count(i, i + found.Length, hours, CountedHours, n =>
        HoursNext().IsMatch(_text[(n.Index + n.Length)..]) ? 1 : null))]);

    private Support Count(int start, int end, int value, (int Value, Regex Words)[] counted, Func<Match, decimal?> unit)
    {
        // The longest words win: "بعد بكره" is not "بكره".
        var words = counted.SelectMany(c => c.Words.Matches(_text).Select(m => (c.Value, m.Index, End: m.Index + m.Length)))
            .Where(m => m.Index < end && m.End > start).OrderByDescending(m => m.End - m.Index).ToList();
        if (words.Count > 0) return words[0].Value == value ? Support.Yes : Support.No;
        var numbers = Digits().Matches(_text).Where(n => n.Index >= start && n.Index < end).ToList();
        if (numbers.Count == 0) return Support.Unsure;
        var match = numbers.LastOrDefault(n => decimal.TryParse(n.Value, CultureInfo.InvariantCulture, out var number) && number < 100_000 && unit(n) is { } per && Math.Round(number * per, 6) == value);
        return match is null ? Support.No : LongerRange().IsMatch(_text[(match.Index + match.Length)..]) ? Support.Unsure : Support.Yes;
    }

    /// <summary>The calendar date in the quote, with the year if one is written. In numbers the day comes first, or the year.</summary>
    public (int Day, int Month, int? Year)? Date(string found, int day, int month)
    {
        foreach (var start in Places(found))
            foreach (var (from, to, d, m, y) in WrittenDates())
                if (from < start + found.Length && to > start && d == day && m == month) return (d, m, y);
        return null;
    }

    private IEnumerable<(int From, int To, int Day, int Month, int? Year)> WrittenDates()
    {
        foreach (Match m in NumericDate().Matches(_text))
        {
            int? year = m.Groups["y"] is { Success: true } y ? int.Parse(y.Value) is < 100 and var two ? 2000 + two : int.Parse(y.Value) : null;
            yield return (m.Index, m.Index + m.Length, int.Parse(m.Groups["d"].Value), int.Parse(m.Groups["m"].Value), year);
        }
        for (var month = 1; month <= 12; month++)
            foreach (var pattern in NamedDates[month - 1])
                foreach (Match m in pattern.Matches(_text))
                    yield return (m.Index, m.Index + m.Length, int.Parse(m.Groups["d"].Value), month, m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : null);
    }

    public Support Weekday(string found, DayOfWeek day) =>
        !Regex.IsMatch(found, day switch
        {
            DayOfWeek.Sunday => "الاحد|الحد|sun|el ?7ad", DayOfWeek.Monday => "الاتنين|الاثنين|mon|etnen|etnein", DayOfWeek.Tuesday => "التلات|الثلاث|tue|talat",
            DayOfWeek.Wednesday => "الاربع|wed|arba3", DayOfWeek.Thursday => "الخميس|thu|khamis|5amis", DayOfWeek.Friday => "الجمعه|fri|gom3a", _ => "السبت|sat|sabt",
        }) ? Support.No : NextWeek().IsMatch(Around(found, 1, 2)) ? Support.Unsure : Support.Yes;

    public bool WorkingDays => Working().IsMatch(_text);
    public static bool MentionsHours(string found) => HourWords().IsMatch(found);

    // ---- Units ----

    public static bool NamesUnit(string found, Unit unit) => Regex.IsMatch(found, unit switch
    {
        Unit.Tonne => @"طن|اطنان|(?<!\p{L})(?:ton|tonne|mt|tn)", Unit.Kilogram => "كيلو|كجم|كغ|kg|kilo",
        Unit.CementBag50Kg => "شيكار|شكار|شكاير|شكاره|bag|shikara|shekara", Unit.ThousandPieces => @"الف|الاف|1000|thousand|(?<!\p{L})alf|\dk",
        Unit.CubicMetre => "متر|مكعب|م3|m3|cubic|metre|meter|cbm", Unit.Piece => "قطع|طوب|حته|واحده|piece|brick|each|pcs", _ => "(?!)",
    });

    public static bool NamesCurrency(string found, string currency) => Regex.IsMatch(found, currency switch
    {
        "EGP" => @"جني|(?<!\p{L})ج(?!\p{L})|ج\.? ?م(?!\p{L})|egp|(?<!\p{L})l\.?e(?!\p{L})|pound|geneh|gneh|gnih",
        "USD" => @"دولار|\$|usd|dollar", "EUR" => @"يورو|€|eur", "SAR" => @"ريال|sar", "AED" => @"درهم|aed", _ => "(?!)",
    });

    // ---- Words ----

    private const string Money = @"(?:جنيه?|ج\.?م?|egp|l\.?e\.?|pounds?|gneh|geneh)";
    private const string K = @"(?:الف|الاف|k|thousand|alf|elf)(?!\p{L})";
    private const string Day = @"(?:يوم|ايام|تيام|days?)";
    private const string Between = @"(?:-|–|ل|لحد|الي|او|to|or|until)";

    [GeneratedRegex(@"(?<![\d]|\d[.,])(?<n>\d+(?:,\d{3})*(?:\.\d+)?)(?!\d|[.,]\d)(?: ?" + Money + @"? و ?(?<pt>\d{1,2}) ?(?:قرش|قروش|piast\w*)"
        + @"|(?: ?(?:(?<k>" + K + @")|(?<m>(?:مليون|million)(?!\p{L}))))?(?: ?(?:(?<half>(?:و ?نصف?|and a half|w ?nos)(?!\p{L}))|(?<quarter>(?:و ?ربع|and a quarter)(?!\p{L}))|(?<less>الا ربع)))?(?(k)|(?(m)|(?: ?(?<k>" + K + @"))?))"
        + @"(?(k)(?:(?: ?و ?| )(?<rest>\d{1,3})(?![\d.,/]*\d)(?! ?" + Day + @"))?|(?(m)(?: ?و ?(?<rest>\d{1,3})(?![\d.,/]*\d) ?(?<restk>" + K + @"))?)))")]
    private static partial Regex Amounts();
    [GeneratedRegex(@"(?:(?:الف|الاف|مليون|thousand|million) ?و ?|\d ?(?:الف|الاف|مليون|thousand|million) )$")] private static partial Regex TailOfANumber();
    [GeneratedRegex(@"^ ?(?:%|٪|/ ?\d|" + Day + @"(?!\p{L})|ساع|hours?|hrs?|قرش|قروش|piast|مم|mm)")] private static partial Regex NotAnAmount();
    [GeneratedRegex(@"\d ?" + Money + "? ?" + Between + " ?$")] private static partial Regex RangeBefore();
    [GeneratedRegex("^ ?" + Money + "? ?" + Between + @" ?\d")] private static partial Regex RangeAfter();
    [GeneratedRegex(@"^\d{1,3}\.\d{3}$")] private static partial Regex AmbiguousPoint();

    [GeneratedRegex(@"نقل|توصيل|شحن|مشال|نولون|deliver|transport|freight|shipping|haulage|taw?seel|sh7n|sha7n|na2l|naql|nakl")] private static partial Regex Transport();
    [GeneratedRegex(@"^(?: [^ ]+){0,2} ?(?:لل|ل|ال)?(?:نقل|توصيل|شحن|deliver|transport|freight|shipping)")] private static partial Regex TransportSoon();
    [GeneratedRegex(@"واصل|تسليم (?:ال)?موقع|to site|on site")] private static partial Regex ToSite();
    [GeneratedRegex(@"طن|(?<!\p{L})(?:tons?|tonnes?|mt|m3|cbm|kg|bags?|bricks?|pieces?|unit|each)(?!\p{L})|كيلو|شيكار|شكار|شكاير|متر|م3|لالف|الالف|طوبه|قطعه")] private static partial Regex PerUnit();
    [GeneratedRegex(@"سعر|price")] private static partial Regex Price();
    [GeneratedRegex(@"نقله|رحله|عربي|تريل|سياره|trip|truck|per load")] private static partial Regex PerTrip();
    [GeneratedRegex(@"كلها|كله|for the order|whole order")] private static partial Regex WholeOrder();
    [GeneratedRegex(@"مجان|بلاش|علينا|علي حسابنا|شامل|من غير (?:مصاريف|تكلفه)|بدون (?:مصاريف|تكلفه)|واصل|تسليم (?:ال)?موقع|3a?lena|magan|balash|free|includ|on us|no charge|delivered|(?<!\d)0(?!\d)")] private static partial Regex Free();
    [GeneratedRegex(@"(?<!من )غير|(?<!\p{L})مش(?!\p{L})|لا يشمل|لا تشمل|(?<!\p{L})not(?!\p{L})|exclu|excl\.|عليكم|عليك(?!\p{L})|حسابك|buyer")] private static partial Regex NotFree();
    [GeneratedRegex(@"عليكم|عليك(?!\p{L})|حسابك|buyer|your (?:cost|account)|[1-9]\d* ?" + Money + @"(?!\p{L})")] private static partial Regex BuyerPays();

    [GeneratedRegex(@"ضريب|ض\.? ?ق|قيمه مضافه|القيمه المضافه|vat|tax|dareba|dariba")] private static partial Regex Tax();
    [GeneratedRegex(@"غير|بدون|مش|لا يشمل|لا تشمل|ما ?يشمل|ما ?عدا|قبل|\+|زائد|يضاف|تضاف|مضاف(?! ?ه)|علاوه|exclu|except|without|not incl|before|plus|extra|excl|mesh|msh|men gheir")] private static partial Regex TaxExtra();
    [GeneratedRegex(@"شامل|يشمل|بالضريب|incl|with|shamel")] private static partial Regex TaxIncluded();

    private static (int, Regex) Words(int value, string words) => (value, new Regex($@"(?<!\p{{L}})(?:{words})(?!\p{{L}})", RegexOptions.CultureInvariant));
    private static readonly (int Value, Regex Words)[] CountedDays =
    [
        Words(0, "النهارده|انهارده|اليوم|today"), Words(1, "بكره|غدا|tomorrow|bokra|bukra|يوم واحد|one day"), Words(2, "بعد (?:بكره|غد|بكرا)|ba3d bokra|يومين|two days|day after tomorrow"),
        Words(3, "(?:تلات|ثلاث|تلت)ه? (?:ايام|تيام)|three days"), Words(4, "اربعه? (?:ايام|تيام)|four days"), Words(5, "خمسه? (?:ايام|تيام)|five days"),
        Words(7, "ل?اسبوع|(?:a|one) week"), Words(14, "ل?اسبوعين|two weeks"), Words(-1, "شهر|شهرين|(?:a|one|two) months?"),
    ];
    private static readonly (int Value, Regex Words)[] CountedHours = [];
    [GeneratedRegex(@"(?<!\d|\d[.,/])\d+(?!\d|[.,/]\d)")] private static partial Regex Digits();
    [GeneratedRegex(@"^ ?(?:شهر|شهور|اشهر|months?)")] private static partial Regex Months();
    [GeneratedRegex(@"^ ?(?:اسبوع|اسابيع|weeks?)")] private static partial Regex WeeksNext();
    [GeneratedRegex(@"^ ?(?:ساع|hours?|hrs?|h(?!\p{L}))")] private static partial Regex HoursNext();
    [GeneratedRegex(@"ساع|hour|\d ?hrs?|\d ?h(?!\p{L})")] private static partial Regex HourWords();
    [GeneratedRegex("^ ?(?:" + Day + ")? ?" + Between + @" ?\d")] private static partial Regex LongerRange();
    [GeneratedRegex(@"ايام عمل|يوم عمل|working|business")] private static partial Regex Working();
    [GeneratedRegex(@"الجاي|الجايه|القادم|المقبل|اللي بعد|next")] private static partial Regex NextWeek();

    [GeneratedRegex(@"(?<!\d|\d[./-])(?:(?<y>\d{4}) ?[./-] ?(?<m>\d{1,2}) ?[./-] ?(?<d>\d{1,2})|(?<d>\d{1,2}) ?(?:[./-]|شهر) ?(?<m>\d{1,2})(?: ?[./-] ?(?<y>\d{4}|\d{2}))?)(?!\d|[/-]\d)")]
    private static partial Regex NumericDate();
    private static readonly Regex[][] NamedDates = [.. new[]
    {
        "يناير|jan(?:uary)?", "فبراير|feb(?:ruary)?", "مارس|mar(?:ch)?", "ابريل|apr(?:il)?", "مايو|may", "يونيو|يونيه|june?",
        "يوليو|يوليه|july?", "اغسطس|aug(?:ust)?", "سبتمبر|sept?(?:ember)?", "اكتوبر|oct(?:ober)?", "نوفمبر|nov(?:ember)?", "ديسمبر|dec(?:ember)?",
    }.Select(name => new[]
    {
        new Regex($@"(?<!\d|\d[.,/])(?<d>\d{{1,2}})(?:st|nd|rd|th)? ?(?:of )?(?:{name})(?!\p{{L}})(?:,? ?(?<y>20[2-9]\d)(?!\d|,\d))?"),
        new Regex($@"(?<!\p{{L}})(?:{name}) (?<d>\d{{1,2}})(?:st|nd|rd|th)?(?!\d|[.,/]\d)(?:,? ?(?<y>20[2-9]\d)(?!\d|,\d))?"),
    })];
}
