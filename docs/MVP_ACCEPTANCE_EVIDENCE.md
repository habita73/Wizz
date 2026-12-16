# أدلة قبول نطاق MVP — لقطة حالة

- **التاريخ:** 2026-12-03
- **الحزمة المرجعية:** v0.6.41
- **حالة الوثيقة:** `PROPOSED — EVIDENCE SNAPSHOT` (لقطة أدلة للمراجعة، لا قرار اعتماد جديد)
- **المرجع الأعلى:** `docs/MVP_AND_ACCEPTANCE.md` (معايير القبول) و`docs/DECISIONS_AND_OPEN_GATES.md` (حالة البوابات)
- **قاعدة صارمة:** لا يُعد وجود اختبار آلي «اجتيازًا» بحد ذاته. العمود «الحالة» يصف ما يمكن إثباته فعليًا من الاختبارات الآلية والتحقق اليدوي المسجل، وما لم يُثبت يبقى مفتوحًا.

## 1. كيف قُرئت هذه اللقطة

1. كل سطر في الجدول أدناه يستند إلى ملف اختبار موجود في `tests/` واسم اختبار قابل للبحث، أو إلى تحقق يدوي مسجل في سجل القرارات أو في وصف الحزمة.
2. أُضيفت في هذه اللقطة اختبارات تكامل في `tests/Wizz.Integration.Tests/MvpAcceptanceEvidenceTests.cs` تغطي منع تكرار الباركود عند الإنشاء والتعديل، والسماح بمنتجات بلا باركود، واستمرار البيع المحلي مع اشتراك منتهٍ، ومنع تكرار حفظ البيع عند إعادة المحاولة بنفس مفتاح العملية (بما فيه نداءان متزامنان)، وبقاء البيع المحفوظ بعد إغلاق الاتصال وفتح اتصال وسياق جديدين على نفس قاعدة البيانات (بيع نقدي وبيع آجل مع المتبقِي وتاريخ الاستحقاق). آخر تشغيل كامل موثق هو `dotnet test Wizz.sln --no-restore --nologo -v q` بتاريخ 2026-12-03: **40 اختبار نواة + 618 اختبار تكامل = 658/658 ناجحة، 0 فاشلة**.
3. ما يعتمد على جهاز أو طابعة أو قارئ فعلي يبقى `NEEDS-VALIDATION` لأن التجربة الميدانية لم تبدأ.
4. رموز الحالة المستخدمة: `AUTOMATED` دليل آلي مباشر، `PARTIAL` دليل آلي جزئي، `MANUAL` تحقق يدوي مسجل، `OPEN` لا دليل، `BLOCKED` ينتظر جهازًا أو قرارًا خارجيًا.

## 2. جدول الأدلة

| المعيار | موضوع الاختبار | الدليل الموجود | الحالة | الفجوة |
|---|---|---|---|---|
| MVP-AT-01 | إعداد متجر ومستخدم وصلاحيات | `SecurityHardeningTests`: `CashierRole_HasOnlyOperationalPermissions`, `ManagerRole_CannotManageUsersBackupsOrPermissions`, `AdminRole_HasEveryPermission`, `PasswordPolicy_EnforcesMinimumRules` | `PARTIAL` | الصلاحيات مؤكدة آليًا؛ حفظ هوية المتجر وإنشاء المستخدم من الواجهة لم يُختبر آليًا |
| MVP-AT-02 | العربية وRTL | `ReportExportServiceTests.BuildPrintHtml_IsRtlAndEscapesUserText`, `ThermalReceiptServiceTests.BuildHtml_Uses80mmRtlAndStoreLetterhead`؛ وفحص متصفح مسجل في v0.6.40 | `MANUAL` | لا اختبار واجهة آلي؛ الهاتف واللوحي غير مُتحققين |
| MVP-AT-03 | تعريف منتج/خدمة ومنع التكرار | `MvpAcceptanceEvidenceTests`: `CreateProduct_DuplicateBarcode_IsRejected`, `UpdateProduct_ToBarcodeOfAnotherProduct_IsRejected`, `UpdateProduct_KeepingItsOwnBarcode_Succeeds`, `ProductsWithoutBarcode_CanBeCreatedRepeatedly`؛ `StockPolicyTests.CreateProduct_RecordsOpeningBalance` | `AUTOMATED` | منع تكرار الباركود مؤكد آليًا؛ منع تكرار الاسم نفسه غير مفروض في الشيفرة الحالية ويبقى قرار منتج |
| MVP-AT-04 | بيع مفرد ومتعدد | `SaleCalculatorTests.Calculate_SingleLine_ReturnsExpectedTotals`, `Calculate_MultipleLines_WithFixedDiscount_ReturnsAccurateBalance`؛ `SaleFlowTests.CashSale_ComputesTotals_AndPersists` | `AUTOMATED` | لا فجوة معروفة في النطاق الحسابي |
| MVP-AT-05 | خصم ومدفوع/متبقٍ | `SaleCalculatorTests` (الخصم والمدفوع والحدود)، `SaleFlowTests.CreditSale_TracksRemaining_AndDueDate`, `SaleCashTenderTests` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-06 | مستند البيع | `ThermalReceiptServiceTests.BuildHtml_IncludesSaleLinesAndTotals`, `BuildHtml_IncludesCashTenderedChangeAndSmallSettlement` | `AUTOMATED` | الادعاء القانوني للوثيقة يبقى معلقًا حتى المراجعة المختصة |
| MVP-AT-07 | انقطاع الإنترنت | مسار البيع محلي بالكامل (SQLite) وليس فيه اتصال شبكي | `OPEN` | لا اختبار فصل شبكة فعلي؛ يحتاج تجربة يدوية موثقة |
| MVP-AT-08 | إغلاق وإعادة فتح التطبيق | `SaleFlowTests.Sale_IsRetrievable_AfterSave` (قراءة من سياق جديد)؛ `MvpAcceptanceEvidenceTests.Sale_SurvivesConnectionClose_AndReopen_MvpAt08` و`CreditSale_SurvivesConnectionClose_AndReopen_MvpAt08` (إغلاق اتصال وسياق، ثم قراءة من اتصال وسياق جديدين على نفس قاعدة البيانات، للبيع النقدي والآجل) | `PARTIAL` | ثبات البيانات بعد الإغلاق/إعادة الفتح مثبت آليًا على مستوى قاعدة البيانات (بما فيه المتبقِي وتاريخ الاستحقاق)؛ إعادة تشغيل العملية الفعلية والإغلاق المفاجئ لا يزالان بلا اختبار |
| MVP-AT-09 | نسخة واستعادة | `BackupServiceTests`: إنشاء وفحص سلامة واستعادة من نسخة صحيحة ورفض التالفة؛ ودليل استعادة يدوي معتمد في 2026-11-17 | `AUTOMATED` + `MANUAL` | لا فجوة في الملف؛ استعادة على جهاز التاجر لم تُدَّعَ |
| MVP-AT-10 | إجراء حساس | `SecurityHardeningTests.AuditLogger_PersistsEntryAndTruncatesLongDetails`, `SecurityStamp_RotatesOnSensitiveChangesOnly` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-11 | تصحيح/إلغاء | `ShiftAndReturnTests.T03_CloseShift_FreezesTotals_AndRejectsLaterCancel`, `T13_StockCard_ShowsCancelAsEntry_WithZeroNet`؛ `StockPolicyTests.CancelSale_RestoresStock` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-12 | AI بسؤال واضح أو غامض | `BuiltInAssistantTests`: `TodaySalesQuestion_ReturnsSalesTotals_NotTopProducts`, `UnknownQuestion_ReturnsNull_SoCallerCanFallBackToModel`؛ `SubjectResolverTests` | `PARTIAL` | لا اختبار يثبت رفض اختلاق قيمة تجارية في كل صياغة غامضة |
| MVP-AT-13 | تعطل AI/نفاد الحصة | `ModelRouterTests.QuotaExceeded_CloudNotAvailable`, `ModelRouter_WithCloudDisabled_CloudNotAvailable` | `PARTIAL` | استمرار البيع الأساسي أثناء تعطل AI لم يُختبر كمسار واجهة كامل |
| MVP-AT-14 | الخصوصية | `FreeCloudEnforcementTests.Chat_WithPaidModel_DoesNotOpenAnyConnection`, `CloudTest_WithoutKey_DoesNotProbeKeyEndpoint` | `AUTOMATED` | فصل موافقة المزامنة عن موافقة AI لم يُختبر آليًا لأن المزامنة غير مفعّلة |
| MVP-AT-15 | إعادة المحاولة/انقطاع أثناء الحفظ | `MvpAcceptanceEvidenceTests.CreateSale_SameOperationId_ReturnsSameSale_NoDuplicate_MvpAt15`, `CreateSale_DifferentOperationIds_CreateTwoSales`؛ `CreateSaleUseCase` يعيد البيع نفسه عند تكرار مفتاح العملية؛ فهرس فريد على `Sales.OperationId` في قاعدة البيانات؛ واجهة البيع تحفظ المفتاح في `localStorage` المتصفح وتسترجعه بعد إعادة تحميل الصفحة | `AUTOMATED` | مثبت آليًا على منطق الحفظ والقاعدة: نفس المفتاح = نفس البيع، مفتاحان مختلفان = بيعان. حفظ المفتاح في المتصفح يقلّل خطر فقدانه عند انقطاع اتصال الواجهة. ما لم يُختبر: انقطاع شبكة حقيقي من المتصفح/العميل أثناء إعادة الإرسال (يحتاج تجربة ميدانية) |
| MVP-AT-16 | تصدير البيانات | `ReportExportServiceTests.BuildCsv_StartsWithUtf8Bom_AndKeepsArabic`, `BuildCsv_EscapesQuotesAndCommas_AndNeutralizesTextFormulas` | `AUTOMATED` | لا اختبار يفحص خلو التصدير من الأسرار وبيانات الاعتماد |
| MVP-AT-17 | حدود الاشتراك | `ModuleCatalogTests.Gate_BlocksEntitlementModuleEvenWhenStoreSaysEnabled`؛ `MvpAcceptanceEvidenceTests.LocalSale_WithExpiredSubscription_StillSucceeds` | `PARTIAL` | البيع المحلي يستمر مع اشتراك منتهٍ (مثبت آليًا)؛ لا اختبار لدورة حياة التجديد أو لسلوك الوحدات المدفوعة بعد الانتهاء |
| MVP-AT-18 | سجل الاختبار | هذه الوثيقة نفسها | `PARTIAL` | لا سجل مستقل لكل نتيجة يشمل الإصدار والبيئة والخطوات؛ اللقطة تجمع الأدلة لا خطوات التنفيذ |
| MVP-AT-19 | بطاقة المخزون والمطابقة | `StockDocumentTests.T01_StockCard_ReconcilesStock_AfterSaleCancelAndEdit`؛ `StockPolicyTests` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-20 | بوابة إغلاق الوردية | `ShiftAndReturnTests.T02_ClosedShift_RejectsModifyAndCancel`, `T02_PreviousBusinessDay_RejectsModifyEvenWithOpenShift` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-21 | ترقيم المستندات | `StockDocumentTests.T04_ParallelDocuments_GetUniqueSequentialNumbers`؛ `DocumentCodeTests` | `PARTIAL` | التزامن المختبر داخل قاعدة واحدة؛ الترقيم عبر سنة جديدة وصيغة السنة يحتاج تأكيدًا |
| MVP-AT-22 | ترحيل المخزون | `StockDocumentTests.T06_Migration_ReconstructsDocuments_AndIsIdempotent` | `AUTOMATED` | لا فجوة معروفة في الترحيل الآلي؛ الترحيل على بيانات متجر حقيقي يحتاج تجربة منفصلة |

## 3. الخلاصة العددية

- **دليل آلي مباشر (`AUTOMATED`):** 13 معيارًا.
- **دليل آلي جزئي (`PARTIAL`):** 7 معايير.
- **تحقق يدوي مسجل (`MANUAL`):** 1 معيار.
- **مفتوح (`OPEN`):** 1 معيار (انقطاع الإنترنت الحقيقي).

المعايير المفتوحة والجزئية **تمنع** اعتبار بوابة قبول التجربة مكتملة. لا تمنع مواصلة التطوير أو الاختبار الآلي.

## 4. ما يجب فعله لإغلاق الفجوات

1. **إعادة المحاولة ومنع الأثر المزدوج (MVP-AT-15):** أُصلح بمفتاح عملية فريد يُحفظ مع البيع ويُعاد به البيع نفسه عند التكرار، مع فهرس فريد في قاعدة البيانات واختبارات تكامل (تكرار متسلسل ومتزامن). المتبقي فقط: تجربة انقطاع/إعادة إرسال حقيقية من واجهة المتصفح على جهاز فعلي.
2. **انقطاع الإنترنت (MVP-AT-07):** اختبار فصل شبكة فعلي أو تجربة يدوية موثقة بخطوات (البيع محلي SQLite، لكن لم يُوثَّق فصل شبكة حقيقي).
3. **دورة حياة الاشتراك (MVP-AT-17):** سلوك الوحدات المدفوعة عند الانتهاء والتجديد؛ البيع المحلي نفسه مثبت آليًا.
4. **منع تكرار اسم المنتج:** الباركود ممنوع تكراره آليًا؛ الاسم غير ممنوع، ويحتاج قرار منتج قبل أي فرض.
5. **إعادة تشغيل العملية والإغلاق المفاجئ (MVP-AT-08):** ثبات البيانات بعد إغلاق الاتصال وفتح اتصال جديد صار مثبتًا آليًا للبيع النقدي والآجل؛ المتبقي اختبار إعادة تشغيل العملية نفسها وإغلاق مفاجئ فعلي.
6. **التجربة الميدانية:** Windows وطابعة وقارئ فعليان قبل أي ادعاء توافق (يشمل MVP-AT-02 والأجهزة).

## 5. حدود هذه اللقطة

- لا تُغيّر حالة أي بوابة في `docs/DECISIONS_AND_OPEN_GATES.md`.
- لا تُثبت جاهزية إطلاق ولا تجربة ميدانية.
- أسماء الاختبارات هنا مأخوذة من الشيفرة الحالية وقد تتغير مع إعادة التسمية؛ المرجع الدائم هو ملف الاختبار نفسه.
