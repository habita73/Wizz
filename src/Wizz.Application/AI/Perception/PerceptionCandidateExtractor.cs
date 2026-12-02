namespace Wizz.Application.AI.Perception;

using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>
/// يستخرج «مرشّحات» من نص ناتج عن تعرّف سابق (OCR/وصف صورة) بوسائل .NET القياسية فقط،
/// دون أي مكتبة خارجية ودون أي اتصال أو كتابة. النص يُفترض أن يُقدَّم من طبقة التقاط محلية؛
/// هذا الصنف لا يلتقط صورة ولا يرسلها، بل يحوّل النص إلى مرشّحات خام يرى المدمج وحده حكمها.
/// </summary>
public static class PerceptionCandidateExtractor
{
    private static readonly Regex PricePattern = new(
        @"(?<price>[\d\u0660-\u0669\u06F0-\u06F9]+(?:[.,\u066B\u066C][\d\u0660-\u0669\u06F0-\u06F9]{1,2})?)",
        RegexOptions.Compiled);

    // نمط أوسع للصفوف المكتظة: يلتقط الكميات مثل 1.000 لاستبعادها من الأسعار.
    private static readonly Regex DenseNumberPattern = new(
        @"[\d\u0660-\u0669\u06F0-\u06F9]+(?:[.,\u066B\u066C][\d\u0660-\u0669\u06F0-\u06F9]+)?",
        RegexOptions.Compiled);

    private static readonly string[] LabelWords =
    {
        "سعر", "السعر", "ثمن", "الثمن", "التمن", "بشحال", "شحال", "اسم", "الاسم", "منتج", "المنتج",
        "مادة", "المادة", "المجموع", "الاجمالي", "الإجمالي", "قطعه", "قطعة", "وحده", "وحدة",
        "كغ", "حبه", "حبة", "علبه", "علبة", "الكميه", "الكمية", "الوحده", "الوحدة"
    };

    // كلمات الوحدة تفصل الكمية عن سعر الوحدة في صفوف الوصولات. ترتيب قارئ الصور قد يجعلها
    // قبل الرقمين أو بعدهما، فتُستخدم لتقديم سعر الوحدة على الكمية ورقم السطر والمجموع.
    private static readonly string[] UnitWords =
    {
        "كغ", "غ", "جرام", "حبة", "حبه", "علبة", "علبه", "لتر", "كيس",
        "kg", "gm", "gr", "ltr", "pc"
    };

    private static readonly char[] TrimChars = { ' ', '\t', '*', '-', '•', ':', '؛', '|', '.', '،' };

    // حروف لاتينية ورموز يخلط قارئ الصور بينها وبين الأرقام (I/O/l/1/0). الرمز المكوّن منها وحدها
    // ليس اسم منتج، بل قراءة مشوّشة لرقم؛ يُستبعد من الأسماء ويبقى في السطر الخام للمراجعة.
    private static readonly char[] DigitLikeChars = { 'o', 'i', 'l', '|', '.', ',', '\'' };

    /// <summary>يحوّل نص التعرّف إلى مرشّحات. سطر فارغ أو بلا محتوى مُفيد يُتجاهل.</summary>
    public static IReadOnlyList<PerceptionCandidate> Extract(string? recognizedText, PerceptionSource source = PerceptionSource.Embedded)
    {
        // السلوك القديم محفوظ لكل من يستدعي هذا الأسلوب: كل القراءات تُعاد كما كانت.
        // التطبيق يستخدم ExtractGroups لفصل القراءة الأساسية عن القراءات المحتملة.
        return ExtractGroups(recognizedText, source)
            .SelectMany(group => group.Candidates)
            .ToList();
    }

    /// <summary>قراءات سطر واحد: مرشّحاته كلها، مع وسم الصف المكتظ الذي يُنتج صيغًا متعددة.</summary>
    public sealed record PerceptionReadingGroup(
        string RawLine,
        bool IsDense,
        IReadOnlyList<PerceptionCandidate> Candidates);

    /// <summary>
    /// يجمع مرشّحات كل سطر على حدة. الصف المكتظ وحده هو الذي يحوي صيغًا متعددة لنفس السطر؛
    /// نمط «رقم ثم اسم» يمثل منتجات مختلفة، فتبقى مرشّحاته كلها أساسية ولا يُسقط منها شيء.
    /// </summary>
    public static IReadOnlyList<PerceptionReadingGroup> ExtractGroups(
        string? recognizedText,
        PerceptionSource source = PerceptionSource.Embedded)
    {
        var result = new List<PerceptionReadingGroup>();
        if (string.IsNullOrWhiteSpace(recognizedText)) return result;

        var normalized = TextNormalizer.Normalize(recognizedText);
        foreach (var rawLine in normalized.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;

            var denseMatches = DenseNumberPattern.Matches(line);
            var firstPrice = PricePattern.Match(line);

            // نمط «رقم ثم اسم» لقرة Windows يُعالَج أولًا؛ صفوف المنتجات لا تُستبعد منه.
            var numberFirst = firstPrice.Success && firstPrice.Index == 0 && IsNumberFirstList(line, denseMatches);

            // أسطر الرأس والذيل (رقم الهاتف والفاتورة والتاريخ والوقت والمجاميع) ليست صفوف منتجات.
            // استبعادها يمنع مولّد الصيغ من اختراع عشرات القراءات المحتملة من أرقامها. النص الخام
            // نفسه يُعرض كما قرأه القارئ في مكان مستقل، فلا يُحذف من العرض ولا يُغيَّر.
            if (!numberFirst && IsMetadataLine(line)) continue;

            // قرة Windows تُخرج النص بترتيبه البصري: الرقم قبل الاسم، وقد تجمع عدة منتجات في سطر واحد
            // (مثال: "12.5 حليب 5 خبز 150 تفاح"). هذا النمط يعني أن كل رقم متبوع باسم قبلي، بلا رقمين
            // متجاورين. إن وُجد رقم بلا اسم بعده (كمية أو مجموع سطر) فالصف مكتظ ويُعالَج أدناه؛ بهذا
            // لا يُقرأ الرقم الزائد في الكمية (1.000 ← 1.00 + 0) سعرًا مستقلًا.
            if (numberFirst)
            {
                result.Add(new PerceptionReadingGroup(line, false, ExtractNumberFirstLine(line, source)));
                continue;
            }

            // صفوف الوصولات المكتظة قد تحوي أكثر من رقم (كمية وسعر وحدة ومجموع سطر).
            // نُنتج مرشّحات لكل صيغة اسم محتملة وكل سعر، ثم يختار باني العرض مرشّحًا أساسيًا واحدًا
            // ويحتفظ بالباقي كقراءات محتملة؛ المحكّم وحده يصدر الحكم على الأساسي.
            if (denseMatches.Count > 1)
            {
                var dense = ExtractDenseLine(line, source);
                if (dense.Count > 0)
                {
                    result.Add(new PerceptionReadingGroup(line, true, dense));
                    continue;
                }
            }

            // النمط المعتاد (الاسم ثم السعر) — سلوكه محفوظ كما كان تمامًا.
            var priceMatch = firstPrice;
            decimal? price = null;
            if (priceMatch.Success && TryParsePrice(priceMatch.Value, out var parsed))
            {
                price = parsed;
            }

            var namePart = priceMatch.Success
                ? line.Remove(priceMatch.Index, priceMatch.Length)
                : line;
            var productName = CleanName(namePart);

            // سطر لم يبقَ منه إلا رموز تشبه الأرقام ليس منتجًا ولا يحوي سعرًا؛ لا يُسجَّل مرشّحًا.
            // بقية المرشّحات الناقصة تُسجَّل — المدمج هو من يرفضها لاحقاً، لا تُسقط هنا صامتاً.
            if (productName is null && price is null) continue;

            var confidence = productName is not null && price.HasValue
                ? 1.0
                : productName is not null || price.HasValue ? 0.5 : 0.0;

            result.Add(new PerceptionReadingGroup(line, false, new[]
            {
                new PerceptionCandidate(productName, price, line, confidence, source)
            }));
        }

        return result;
    }

    /// <summary>
    /// يختار مرشّحًا أساسيًا واحدًا لكل صف مكتظ، ويحتفظ ببقية الصيغ كقراءات محتملة للمراجعة.
    /// يُفضَّل ما يطابق اسمه وسعره بيانات المتجر، ثم ما يطابق اسمه فقط، ثم أول قراءة. هذا اختيار عرض
    /// من بيانات متاحة أصلًا، ولا يُصدر حكمًا جديدًا: المحكّم وحده يقرّر القبول بعد ذلك.
    /// الصفوف غير المكتظة تبقى مرشّحاتها كلها أساسية.
    /// </summary>
    public static (IReadOnlyList<PerceptionCandidate> Primaries, IReadOnlyList<PerceptionCandidate> PossibleReadings)
        SelectPrimaryReadings(
            IReadOnlyList<PerceptionReadingGroup> groups,
            IReadOnlyDictionary<string, IReadOnlyList<decimal>> knownProducts)
    {
        var primaries = new List<PerceptionCandidate>();
        var possible = new List<PerceptionCandidate>();

        foreach (var group in groups)
        {
            if (!group.IsDense || group.Candidates.Count <= 1)
            {
                primaries.AddRange(group.Candidates);
                continue;
            }

            var primary = group.Candidates.FirstOrDefault(candidate =>
                              IsKnownNameAndPrice(candidate, knownProducts))
                          ?? group.Candidates.FirstOrDefault(candidate =>
                              IsKnownName(candidate.ProductName, knownProducts))
                          ?? group.Candidates[0];

            primaries.Add(primary);
            possible.AddRange(group.Candidates.Where(candidate => !ReferenceEquals(candidate, primary)));
        }

        return (primaries, possible);
    }

    private static bool IsKnownNameAndPrice(
        PerceptionCandidate candidate,
        IReadOnlyDictionary<string, IReadOnlyList<decimal>> knownProducts)
    {
        if (candidate.Price is not { } price || string.IsNullOrWhiteSpace(candidate.ProductName)) return false;
        return knownProducts.TryGetValue(TextNormalizer.Normalize(candidate.ProductName), out var prices)
               && prices.Contains(price);
    }

    private static bool IsKnownName(
        string? productName,
        IReadOnlyDictionary<string, IReadOnlyList<decimal>> knownProducts)
    {
        if (string.IsNullOrWhiteSpace(productName)) return false;
        return knownProducts.ContainsKey(TextNormalizer.Normalize(productName));
    }

    /// <summary>
    /// يعالج سطرًا يبدأ برقم (نمط قرة Windows): يقرن كل رقم بالقطعة التي تليه حتى الرقم التالي،
    /// فيُنتج مرشّحًا لكل منتج. القطعة بلا اسم تُتجاهل — لا يُختلق رقم ولا اسم.
    /// </summary>
    private static IReadOnlyList<PerceptionCandidate> ExtractNumberFirstLine(string line, PerceptionSource source)
    {
        var result = new List<PerceptionCandidate>();
        var matches = PricePattern.Matches(line);

        for (var i = 0; i < matches.Count; i++)
        {
            var priceMatch = matches[i];
            if (!TryParsePrice(priceMatch.Value, out var price)) continue;

            var nameStart = priceMatch.Index + priceMatch.Length;
            var nameEnd = i + 1 < matches.Count ? matches[i + 1].Index : line.Length;
            var nameSegment = line[nameStart..nameEnd];
            var productName = CleanName(nameSegment);
            if (productName is null) continue;

            result.Add(new PerceptionCandidate(productName, price, line, 1.0, source));
        }

        return result;
    }

    /// <summary>
    /// يقرّر هل الصف نمط «رقم ثم اسم» لقرة Windows: كل رقم متبوع بقطعة اسم قبل الرقم التالي،
    /// بلا رقمين متجاورين. رقمان متجاوران يعنيان صف وصل مكتظ (كمية + سعر + مجموع).
    /// </summary>
    private static bool IsNumberFirstList(string line, MatchCollection numbers)
    {
        for (var i = 0; i < numbers.Count - 1; i++)
        {
            var between = line[(numbers[i].Index + numbers[i].Length)..numbers[i + 1].Index];
            if (string.IsNullOrWhiteSpace(between)) return false;
        }

        if (numbers.Count > 0)
        {
            var last = numbers[^1];
            if (string.IsNullOrWhiteSpace(line[(last.Index + last.Length)..])) return false;
        }

        return true;
    }

    /// <summary>
    /// يعالج صفًا يضم أكثر من رقم. الكميات (ذات الخانات العشرية الثلاث) تُستبعد،
    /// ويُكوَّن مرشّح للاسم الكامل ولكل كلمة مفردة مقابل كل سعر محتمل.
    /// لا يُختلق اسم ولا رقم، والمدمج وحده يحكم على المرشّحات.
    /// </summary>
    private static IReadOnlyList<PerceptionCandidate> ExtractDenseLine(string line, PerceptionSource source)
    {
        var matches = DenseNumberPattern.Matches(line);
        var prices = new List<decimal>();
        foreach (Match match in matches)
        {
            if (!IsPriceToken(match.Value)) continue;
            if (!TryParsePrice(match.Value, out var price)) continue;
            if (!prices.Contains(price)) prices.Add(price);
        }
        if (prices.Count == 0) return Array.Empty<PerceptionCandidate>();

        // سعر الوحدة هو الأجدَر بأن يكون القراءة الأساسية للصف؛ الكمية ورقم السطر ومجموع الصف
        // تبقى قراءات محتملة للمراجعة، ولا تُحذف. إن لم توجد كلمة وحدة تُحدّد ذلك، يُحتفظ
        // بالترتيب القديم تمامًا فلا يتغيّر سلوك الصفوف التي لا تحوي وحدة.
        var unitPrice = FindUnitPrice(line, matches);
        if (unitPrice is { } unit && prices.Contains(unit))
        {
            prices.Remove(unit);
            prices.Insert(0, unit);
        }

        var withoutNumbers = line;
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            withoutNumbers = withoutNumbers.Remove(matches[i].Index, matches[i].Length);
        }

        var tokens = CleanTokens(withoutNumbers);
        if (tokens.Count == 0) return Array.Empty<PerceptionCandidate>();

        var names = new List<string> { string.Join(' ', tokens) };
        names.AddRange(tokens.Where(t => t.Length >= 2));

        var result = new List<PerceptionCandidate>();
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            foreach (var price in prices)
            {
                if (result.Count >= 24) return result;
                result.Add(new PerceptionCandidate(name, price, line, 0.8, source));
            }
        }
        return result;
    }

    /// <summary>
    /// يحدّد سعر الوحدة في صف مكتظ بالاستئناس بآخر كلمة وحدة: الرقم الصالح الذي يليها هو سعر
    /// الوحدة غالبًا، وإن لم يوجد فالرقم الصالح الذي يسبقها مباشرة. الكمية ذات الخانات العشرية
    /// الثلاث لا تُعدّ سعرًا، ورقم السطر وإجمالي الصف يبقيان قراءات محتملة لا أساسية.
    /// </summary>
    private static decimal? FindUnitPrice(string line, MatchCollection numbers)
    {
        var unitIndex = -1;
        foreach (var word in UnitWords)
        {
            var index = line.LastIndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (index > unitIndex) unitIndex = index;
        }
        if (unitIndex < 0) return null;

        foreach (Match match in numbers)
        {
            if (match.Index <= unitIndex || !IsPriceToken(match.Value)) continue;
            if (TryParsePrice(match.Value, out var after)) return after;
        }

        decimal? before = null;
        foreach (Match match in numbers)
        {
            if (match.Index >= unitIndex || !IsPriceToken(match.Value)) continue;
            if (TryParsePrice(match.Value, out var parsed)) before = parsed;
        }
        return before;
    }

    /// <summary>
    /// سطر بيانات وصفية لا يُنتج مرشّحات منتجات: إمّا يحوي فاصل تسمية (كالنقطة والفاصلة المنقوطة)
    /// قبل أرقامه، وإمّا بلا أرقام، وإمّا يحوي عدة أرقام صحيحة بلا فاصل عشري (هاتف، تاريخ، عنوان).
    /// صف المنتج يحوي سعرًا عشريًا، أو رقمًا صحيحًا واحدًا، ولا يستخدم فاصل تسمية قبل أرقامه.
    /// </summary>
    private static bool IsMetadataLine(string line)
    {
        if (line.Contains(':') || line.Contains('؛')) return true;

        var numbers = DenseNumberPattern.Matches(line);
        if (numbers.Count == 0) return true;

        foreach (Match match in numbers)
        {
            if (match.Value.IndexOfAny(new[] { '.', ',', '\u066B', '\u066C' }) >= 0) return false;
        }

        return numbers.Count > 1;
    }

    private static bool IsPriceToken(string raw)
    {
        var separator = raw.IndexOfAny(new[] { '.', ',', '\u066B', '\u066C' });
        return separator < 0 || raw.Length - separator - 1 <= 2;
    }

    private static bool TryParsePrice(string raw, out decimal price) =>
        decimal.TryParse(
            TextNormalizer.Normalize(raw)
                .Replace(',', '.')
                .Replace('\u066B', '.')
                .Replace('\u066C', '.'),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out price);

    private static string? CleanName(string segment)
    {
        var name = string.Join(' ', CleanTokens(segment)).Trim(TrimChars);
        return name.Length == 0 ? null : name;
    }

    private static IReadOnlyList<string> CleanTokens(string segment) =>
        segment
            .Split(new[] { ' ', '\t', '-', '|', '/' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim(TrimChars))
            .Where(t => t.Length > 0 && !LabelWords.Contains(t, StringComparer.Ordinal))
            .Where(t => !t.Any(char.IsDigit))
            .Where(t => !IsDigitLikeToken(t))
            .ToList();

    private static bool IsDigitLikeToken(string token) =>
        token.Length > 0 && token.All(c => DigitLikeChars.Contains(char.ToLowerInvariant(c)));
}
