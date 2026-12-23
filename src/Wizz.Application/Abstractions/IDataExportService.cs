namespace Wizz.Application.Abstractions;

/// <summary>
/// تصدير البيانات التجارية الأساسية في ملف قابل للقراءة والتنزيل.
/// لا يتضمن المخرج كلمات المرور ولا رموز الجلسات ولا مفاتيح الخدمات.
/// </summary>
public interface IDataExportService
{
    /// <summary>ينشئ ملف تصدير جديدًا ببيانات المتجر الحالية.</summary>
    Task<DataExportResult> ExportAsync(CancellationToken ct = default);
}

/// <summary>نتيجة تصدير البيانات: اسم الملف ونوعه ومحتواه وجدول عدد الصفوف لكل جدول.</summary>
public sealed record DataExportResult(
    string FileName,
    string ContentType,
    byte[] Content,
    DateTime ExportedAtUtc,
    IReadOnlyDictionary<string, int> RowCounts);
