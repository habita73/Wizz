using Wizz.Application.AI;
using Wizz.Application.AI.Perception;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات اصطناعية لدقة قراءة النص العربي في مسار «الورقة تتكلم»:
/// رموز اتجاه وصيغ عرض وأرقام عربية-هندية وحروف فارسية شائعة في مخرجات التعرّف.
/// النصوص مركّبة يدويًا؛ لا صور حقيقية ولا بيانات متجر حقيقية.
/// </summary>
public sealed class ArabicOcrAccuracyTests
{
    [Fact]
    public void Normalize_RemovesInvisibleLayoutMarks()
    {
        var raw = "\u200F\u200Bحليب\uFEFF ١٢٫٥";

        var normalized = TextNormalizer.Normalize(raw);

        Assert.Equal("حليب 12٫5", normalized);
    }

    [Fact]
    public void Normalize_MapsPersianVariantsAndLigature()
    {
        Assert.Equal(TextNormalizer.Normalize("زيت"), TextNormalizer.Normalize("زیت"));
        Assert.Equal(TextNormalizer.Normalize("كزبرة"), TextNormalizer.Normalize("کزبرة"));
        Assert.Equal("لا", TextNormalizer.Normalize("ﻻ"));
    }

    [Fact]
    public void Normalize_KeepsExistingArabicMappings()
    {
        Assert.Equal(TextNormalizer.Normalize("أحمد"), TextNormalizer.Normalize("احمد"));
        Assert.Equal("سعر", TextNormalizer.Normalize("سَعْر"));
        Assert.Equal("2026", TextNormalizer.Normalize("٢٠٢٦"));
    }

    [Fact]
    public void Extractor_ReadsArabicIndicDigitsAndDecimalSeparator()
    {
        var candidates = PerceptionCandidateExtractor.Extract("حليب ١٢٫٥");

        var candidate = Assert.Single(candidates);
        Assert.Equal("حليب", candidate.ProductName);
        Assert.Equal(12.5m, candidate.Price);
    }

    [Fact]
    public void Adjudicator_MatchesPersianYehAgainstStoreName()
    {
        var candidates = PerceptionCandidateExtractor.Extract("زیت ٢٥٫٠٠");
        var known = new Dictionary<string, IReadOnlyList<decimal>> { ["زيت"] = new[] { 25m } };

        var result = PerceptionAdjudicator.Adjudicate(candidates, known);

        var verdict = Assert.Single(result.Candidates);
        Assert.True(verdict.Accepted);
        Assert.Equal(PerceptionAdjudicator.AcceptedReason, verdict.Reason);
        Assert.False(result.WrittenToDatabase);
    }

    [Fact]
    public void NumericCleanup_SuggestsCorrectionInsideArabicIndicToken()
    {
        var analysis = OcrNumericCleanup.Analyze("حليب ١٢٫OO");

        var hint = Assert.Single(analysis.Hints);
        Assert.Equal("١٢٫OO", hint.Original);
        Assert.Equal("12.00", hint.Suggested);
    }

    [Fact]
    public void NumericCleanup_DoesNotSuggestForCleanArabicIndicNumber()
    {
        Assert.Empty(OcrNumericCleanup.Analyze("حليب ١٢٫٥").Hints);
    }
}
