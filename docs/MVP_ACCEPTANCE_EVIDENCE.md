# أدلة قبول نطاق MVP — لقطة حالة

- **التاريخ:** 2026-12-03
- **الحزمة المرجعية:** v0.6.41
- **حالة الوثيقة:** `PROPOSED — EVIDENCE SNAPSHOT` (لقطة أدلة للمراجعة، لا قرار اعتماد جديد)
- **المرجع الأعلى:** `docs/MVP_AND_ACCEPTANCE.md` (معايير القبول) و`docs/DECISIONS_AND_OPEN_GATES.md` (حالة البوابات)
- **قاعدة صارمة:** لا يُعد وجود اختبار آلي «اجتيازًا» بحد ذاته. العمود «الحالة» يصف ما يمكن إثباته فعليًا من الاختبارات الآلية والتحقق اليدوي المسجل، وما لم يُثبت يبقى مفتوحًا.

## 1. كيف قُرئت هذه اللقطة

1. كل سطر في الجدول أدناه يستند إلى ملف اختبار موجود في `tests/` واسم اختبار قابل للبحث، أو إلى تحقق يدوي مسجل في سجل القرارات أو في وصف الحزمة.
2. لم تُشغَّل اختبارات جديدة لهذه اللقطة. آخر تشغيل موثق هو `dotnet test Wizz.sln --no-restore --nologo -v q` بتاريخ 2026-12-02: **40 اختبار نواة + 608 اختبارات تكامل = 648/648 ناجحة، 0 فاشلة**.
3. ما يعتمد على جهاز أو طابعة أو قارئ فعلي يبقى `NEEDS-VALIDATION` لأن التجربة الميدانية لم تبدأ.
4. رموز الحالة المستخدمة: `AUTOMATED` دليل آلي مباشر، `PARTIAL` دليل آلي جزئي، `MANUAL` تحقق يدوي مسجل، `OPEN` لا دليل، `BLOCKED` ينتظر جهازًا أو قرارًا خارجيًا.

## 2. جدول الأدلة

| المعيار | موضوع الاختبار | الدليل الموجود | الحالة | الفجوة |
|---|---|---|---|---|
| MVP-AT-01 | إعداد متجر ومستخدم وصلاحيات | `SecurityHardeningTests`: `CashierRole_HasOnlyOperationalPermissions`, `ManagerRole_CannotManageUsersBackupsOrPermissions`, `AdminRole_HasEveryPermission`, `PasswordPolicy_EnforcesMinimumRules` | `PARTIAL` | الصلاحيات مؤكدة آليًا؛ حفظ هوية المتجر وإنشاء المستخدم من الواجهة لم يُختبر آليًا |
| MVP-AT-02 | العربية وRTL | `ReportExportServiceTests.BuildPrintHtml_IsRtlAndEscapesUserText`, `ThermalReceiptServiceTests.BuildHtml_Uses80mmRtlAndStoreLetterhead`؛ وفحص متصفح مسجل في v0.6.40 | `MANUAL` | لا اختبار واجهة آلي؛ الهاتف واللوحي غير مُتحققين |
| MVP-AT-03 | تعريف منتج/خدمة ومنع التكرار | `StockPolicyTests.CreateProduct_RecordsOpeningBalance`, `UpdateProduct_DoesNotOverwriteStock_FromFormValue`؛ `BarcodeScanMatcherTests` | `PARTIAL` | لا اختبار مباشر لرفض رمز/اسم مكرر وفق السياسة المعلنة |
| MVP-AT-04 | بيع مفرد ومتعدد | `SaleCalculatorTests.Calculate_SingleLine_ReturnsExpectedTotals`, `Calculate_MultipleLines_WithFixedDiscount_ReturnsAccurateBalance`؛ `SaleFlowTests.CashSale_ComputesTotals_AndPersists` | `AUTOMATED` | لا فجوة معروفة في النطاق الحسابي |
| MVP-AT-05 | خصم ومدفوع/متبقٍ | `SaleCalculatorTests` (الخصم والمدفوع والحدود)، `SaleFlowTests.CreditSale_TracksRemaining_AndDueDate`, `SaleCashTenderTests` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-06 | مستند البيع | `ThermalReceiptServiceTests.BuildHtml_IncludesSaleLinesAndTotals`, `BuildHtml_IncludesCashTenderedChangeAndSmallSettlement` | `AUTOMATED` | الادعاء القانوني للوثيقة يبقى معلقًا حتى المراجعة المختصة |
| MVP-AT-07 | انقطاع الإنترنت | مسار البيع محلي بالكامل (SQLite) وليس فيه اتصال شبكي | `OPEN` | لا اختبار فصل شبكة فعلي؛ يحتاج تجربة يدوية موثقة |
| MVP-AT-08 | إغلاق وإعادة فتح التطبيق | `SaleFlowTests.Sale_IsRetrievable_AfterSave` (قراءة من سياق جديد) | `PARTIAL` | إعادة تشغيل العملية الفعلية لا اختبار العملية نفسها؛ لا اختبار إغلاق مفاجئ |
| MVP-AT-09 | نسخة واستعادة | `BackupServiceTests`: إنشاء وفحص سلامة واستعادة من نسخة صحيحة ورفض التالفة؛ ودليل استعادة يدوي معتمد في 2026-11-17 | `AUTOMATED` + `MANUAL` | لا فجوة في الملف؛ استعادة على جهاز التاجر لم تُدَّعَ |
| MVP-AT-10 | إجراء حساس | `SecurityHardeningTests.AuditLogger_PersistsEntryAndTruncatesLongDetails`, `SecurityStamp_RotatesOnSensitiveChangesOnly` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-11 | تصحيح/إلغاء | `ShiftAndReturnTests.T03_CloseShift_FreezesTotals_AndRejectsLaterCancel`, `T13_StockCard_ShowsCancelAsEntry_WithZeroNet`؛ `StockPolicyTests.CancelSale_RestoresStock` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-12 | AI بسؤال واضح أو غامض | `BuiltInAssistantTests`: `TodaySalesQuestion_ReturnsSalesTotals_NotTopProducts`, `UnknownQuestion_ReturnsNull_SoCallerCanFallBackToModel`؛ `SubjectResolverTests` | `PARTIAL` | لا اختبار يثبت رفض اختلاق قيمة تجارية في كل صياغة غامضة |
| MVP-AT-13 | تعطل AI/نفاد الحصة | `ModelRouterTests.QuotaExceeded_CloudNotAvailable`, `ModelRouter_WithCloudDisabled_CloudNotAvailable` | `PARTIAL` | استمرار البيع الأساسي أثناء تعطل AI لم يُختبر كمسار واجهة كامل |
| MVP-AT-14 | الخصوصية | `FreeCloudEnforcementTests.Chat_WithPaidModel_DoesNotOpenAnyConnection`, `CloudTest_WithoutKey_DoesNotProbeKeyEndpoint` | `AUTOMATED` | فصل موافقة المزامنة عن موافقة AI لم يُختبر آليًا لأن المزامنة غير مفعّلة |
| MVP-AT-15 | إعادة المحاولة/انقطاع أثناء الحفظ | لا اختبار مخصص | `OPEN` | يحتاج اختبار تكامل لإعادة المحاولة ومنع الأثر المزدوج |
| MVP-AT-16 | تصدير البيانات | `ReportExportServiceTests.BuildCsv_StartsWithUtf8Bom_AndKeepsArabic`, `BuildCsv_EscapesQuotesAndCommas_AndNeutralizesTextFormulas` | `AUTOMATED` | لا اختبار يفحص خلو التصدير من الأسرار وبيانات الاعتماد |
| MVP-AT-17 | حدود الاشتراك | `ModuleCatalogTests.Gate_BlocksEntitlementModuleEvenWhenStoreSaysEnabled` | `PARTIAL` | لا اختبار لدورة حياة انتهاء الاشتراك ولا لضمان بقاء بيانات العميل متاحة |
| MVP-AT-18 | سجل الاختبار | هذه الوثيقة نفسها | `PARTIAL` | لا سجل مستقل لكل نتيجة يشمل الإصدار والبيئة والخطوات؛ اللقطة تجمع الأدلة لا خطوات التنفيذ |
| MVP-AT-19 | بطاقة المخزون والمطابقة | `StockDocumentTests.T01_StockCard_ReconcilesStock_AfterSaleCancelAndEdit`؛ `StockPolicyTests` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-20 | بوابة إغلاق الوردية | `ShiftAndReturnTests.T02_ClosedShift_RejectsModifyAndCancel`, `T02_PreviousBusinessDay_RejectsModifyEvenWithOpenShift` | `AUTOMATED` | لا فجوة معروفة |
| MVP-AT-21 | ترقيم المستندات | `StockDocumentTests.T04_ParallelDocuments_GetUniqueSequentialNumbers`؛ `DocumentCodeTests` | `PARTIAL` | التزامن المختبر داخل قاعدة واحدة؛ الترقيم عبر سنة جديدة وصيغة السنة يحتاج تأكيدًا |
| MVP-AT-22 | ترحيل المخزون | `StockDocumentTests.T06_Migration_ReconstructsDocuments_AndIsIdempotent` | `AUTOMATED` | لا فجوة معروفة في الترحيل الآلي؛ الترحيل على بيانات متجر حقيقي يحتاج تجربة منفصلة |

## 3. الخلاصة العددية

- **دليل آلي مباشر (`AUTOMATED`):** 11 معيارًا.
- **دليل آلي جزئي (`PARTIAL`):** 8 معايير.
- **تحقق يدوي مسجل (`MANUAL`):** 1 معيار.
- **مفتوح (`OPEN`):** 2 معياران (انقطاع الإنترنت، إعادة المحاولة).

المعايير المفتوحة والجزئية **تمنع** اعتبار بوابة قبول التجربة مكتملة. لا تمنع مواصلة التطوير أو الاختبار الآلي.

## 4. ما يجب فعله لإغلاق الفجوات

1. اختبار تكامل لإعادة المحاولة أثناء الحفظ ومنع العملية المزدوجة (MVP-AT-15).
2. اختبار تكامل لفصل الشبكة أثناء البيع (MVP-AT-07) أو تجربة يدوية موثقة بخطوات وفصل فعلي.
3. اختبار رفض المنتج/الرمز المكرر وفق السياسة المعلنة (MVP-AT-03).
4. اختبار دورة حياة الاشتراك وضمان وصول البيانات الأساسية بعد انتهائه (MVP-AT-17).
5. تجربة ميدانية على جهاز Windows وطابعة وقارئ فعليين قبل أي ادعاء توافق (يشمل MVP-AT-02 والأجهزة).

## 5. حدود هذه اللقطة

- لا تُغيّر حالة أي بوابة في `docs/DECISIONS_AND_OPEN_GATES.md`.
- لا تُثبت جاهزية إطلاق ولا تجربة ميدانية.
- أسماء الاختبارات هنا مأخوذة من الشيفرة الحالية وقد تتغير مع إعادة التسمية؛ المرجع الدائم هو ملف الاختبار نفسه.
