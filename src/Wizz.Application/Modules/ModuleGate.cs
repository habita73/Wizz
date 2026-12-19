namespace Wizz.Application.Modules;

using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Domain;

/// <summary>
/// بوابة تشغيل الوحدات. تحمي من تفعيل وحدة غير معروفة أو تحتاج مؤهّلًا
/// غير موجود، حتى لو حاول الملف المحلي تفعيلها.
/// </summary>
public sealed class ModuleGate : IModuleGate
{
    private readonly ModuleCatalog _catalog;
    private readonly IModuleStateStore _store;
    private readonly IUnitOfWork? _unitOfWork;

    public ModuleGate(ModuleCatalog catalog, IModuleStateStore store, IUnitOfWork? unitOfWork = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _unitOfWork = unitOfWork;
    }

    public bool IsEnabled(string moduleId)
    {
        var descriptor = _catalog.Find(moduleId);
        if (descriptor is null) return false;
        if (UnavailabilityReason(descriptor) is not null) return false;
        return _store.IsEnabled(descriptor.Id);
    }

    public ModuleStatus? GetStatus(string moduleId)
    {
        var descriptor = _catalog.Find(moduleId);
        return descriptor is null ? null : BuildStatus(descriptor);
    }

    public IReadOnlyList<ModuleStatus> GetAllStatuses()
        => _catalog.All.Select(BuildStatus).ToList().AsReadOnly();

    private ModuleStatus BuildStatus(ModuleDescriptor descriptor)
    {
        var reason = UnavailabilityReason(descriptor);
        var enabled = reason is null && _store.IsEnabled(descriptor.Id);
        return new ModuleStatus(
            descriptor,
            enabled,
            reason is null ? ModuleAvailability.Available : ModuleAvailability.Unavailable,
            reason);
    }

    private string? UnavailabilityReason(ModuleDescriptor descriptor)
    {
        if (descriptor.LicenseCapability == ModuleLicenseCapability.RequiresEntitlement)
        {
            var hasActiveSubscription = HasActiveSubscription();
            if (!hasActiveSubscription)
                return "تتطلب مؤهّل ترخيص، وانتهت صلاحية الاشتراك أو لم يتم تفعيله.";
        }
        return null;
    }

    private bool HasActiveSubscription()
    {
        // إذا لم نكن نمرر وحدة عمل (IUnitOfWork)، نتعامل مع الاشتراك الحالي على أنه "غير موجود"
        // فيُغلق الباب أمام الوحدة (الحفاظ على السلوك القديم في غياب البيانات الجديدة).
        if (_unitOfWork is null) return false;

        // نحسب اشتراكًا نشطًا غير منتهي (ExpiresAt > الآن).
        // الاشتراكات المنتهية أو الملغاة تُدرج على أنّها "لا يوجد اشتراك".
        return _unitOfWork.Db.Set<Subscription>()
            .Any(s => s.Status == SubscriptionStatus.Active &&
                      (s.ExpiresAt == null || s.ExpiresAt > DateTime.UtcNow));
    }
}
