# سجل نتائج التشغيلات الآلية — لقطة أدلة

- **التاريخ:** 2026-12-20
- **الحزمة المرجعية:** v0.6.49
- **حالة الوثيقة:** `PROPOSED — EVIDENCE LOG` (سجل تنفيذ موثّق؛ لا قرار اعتماد جديد)
- **المرجع الأعلى:** `docs/MVP_ACCEPTANCE_EVIDENCE.md` (جدول الأدلة) و`docs/DECISIONS_AND_OPEN_GATES.md` (سجل التنفيذ)

## 1. التشغيل

- **المشروع:** Wizz
- **الأوامر:** `dotnet test Wizz.sln --no-restore --nologo -v q`
- **البنية:** .NET 10 (SDK 10.0.405)، إصدارات `net10.0`، تنفيذ `Debug`
- **بيئة:** جهاز التطوير (Windows)، بيانات اصطناعية فقط، قاعدة بيانات SQLite في الذاكرة

## 2. النتيجة الحرفية

| المشروع | الناجح | الفاشل | المخطوط | المخطوط الفعلي | ملاحظة |
|---|---:|---:|---:|---:|---|
| Wizz.Domain.Tests | 40 | 0 | 40 | 40 | `--nologo -v q` |
| Wizz.Integration.Tests | 635 | 0 | 635 | 635 | `--nologo -v q` |
| Wizz.Presentation.Tests | 5 | 0 | 5 | 5 | `--nologo -v q` |
| المجموع | 680 | 0 | 680 | 680 | |

- **النتيجة النهائية:** `Passed!` مع `Failed: 0` و`Skipped: 0` للملفات الثلاثة.
- **التكرار:** نُفّذ التشغيل مرة بواسطة وكيل فرعي بموديل `opencode/deepseek-v4.1-flash-free`، ومرة ثانية للتحقق المستقل؛ نتيجتا متطابقتان تمامًا.

## 3. الاختبارات الجديدة في هذا التاريخ

أُضيفت ١٧ اختبارًا في أربعة ملفات اختبار تكامل. لم يُغيَّر أي كود إنتاج أو مخطط أو واجهة أو منطق حسابات.

| الملف | الاختبارات الجديدة |
|---|---|
| `tests/Wizz.Integration.Tests/BuiltInAssistantTests.cs` | `AmbiguousPriceQuestion_WithoutProductName_AsksForProductInsteadOfInventingPrice`، `PriceQuestion_ForUnknownProduct_DoesNotReturnAnotherProductPrice`، `UnknownProfitQuestion_ReturnsNull_InsteadOfInventingFinancialValue`، `AmbiguousSalesQuestion_WithoutStoredSales_ReportsZeroNotProductPrice` |
| `tests/Wizz.Integration.Tests/MvpAcceptanceEvidenceTests.cs` | `InitializeStore_PersistsBusinessIdentity_AndGetSettingsReadsItBack_MvpAt01`، `UserCreationWorkflow_PersistsHashedPasswordAndRolePermissions_MvpAt01`، `CreateSaleUseCase_HasNoAiOrModelRouterDependency_MvpAt13`، `CashSale_Succeeds_WithoutAnyAiServiceInTheFlow_MvpAt13`، `SubscriptionLifecycle_ExpireThenRenew_RestoresActiveState_MvpAt17`، `SubscriptionLifecycle_ExpireAndRenew_PersistAcrossDbContexts_MvpAt17`، `EntitlementModuleGate_StaysClosedBeforeAndAfterSubscriptionExpiry_MvpAt17`، `IncludedModule_EnableThenDisable_UpdatesGateAndAudits_MvpAt17` |
| `tests/Wizz.Integration.Tests/ReportExportServiceTests.cs` | `ReportExport_DoesNotLeakCredentialMarkers_InCsvOrHtml`، `ReportExportInputTypes_ExposeNoCredentialOrSecretFields` |
| `tests/Wizz.Integration.Tests/StockDocumentTests.cs` | `Format_UsesFourOrTwoDigitYear_AndChangesAtYearBoundary`، `AllocateAsync_AcrossNewYear_KeepsSeparateSequencePerYear`، `AdjustStock_AcrossNewYear_UsesStoreYearDigitsAndSeparateSequences_MvpAt21` |

الفجوات التي أُغلقت محليًا في هذا التاريخ: MVP-AT-12 (بصياغات تمثيلية لا شاملة)، MVP-AT-16، MVP-AT-18 (سجل النتائج المستقل)، MVP-AT-21 (صيغة السنة وتسلسل كل سنة). ما بقي جزئيًا في ذلك التاريخ: MVP-AT-01 (مسار الواجهة الكامل)، MVP-AT-13 (المتصفح أثناء تعطل AI)، MVP-AT-17 (إعادة فتح وحدة مدفوعة بعد التجديد)، MVP-AT-08 (الإغلاق المفاجئ وانقطاع الكهرباء). أُغلق دليل MVP-AT-17 لاحقًا في تشغيل 2026-12-19 أدناه.

## 4. ملاحظات

- لا تُستثنى أي نتيجة؛ صفر فاشل وصفر مخطوط.
- البيانات المستخدمة اختبارات اصطناعية فقط؛ لا مفاتيح أو كلمات مرور حقيقية.
- لا تغيّر هذا التاريخ أي بوابة أو معيار إلى حالة معتمدة.
- آخر سجل تشغيل سابق موثّق في `docs/MVP_ACCEPTANCE_EVIDENCE.md` (2026-12-16: 658/658). لا يُحسب هذا السجل بديلًا عن السجل الفعلي أعلاه.

## 5. تشغيل 2026-12-19 — بعد ربط بوابة الوحدات بالاشتراك (MVP-AT-17)

- **التغيير:** عُدِّلت `ModuleGate` لتربط السماح بوحدات `RequiresEntitlement` بوجود اشتراك `Active` غير منتهٍ، وسُجّلت البوابة في DI مع `IUnitOfWork`، وحُدّث اختبار البوابة ليثبت النشط → مفتوح، الانتهاء → مغلق، التجديد → مفتوح.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Failed: 0, Passed: 40, Total: 40` لـ `Wizz.Domain.Tests`، و`Failed: 0, Passed: 635, Total: 635` لـ `Wizz.Integration.Tests`؛ المجموع **675/675 ناجحًا، 0 فاشل**.
- **الحدود:** لا تغيير مخطط أو migrations أو حسابات أموال أو مخزون؛ لا رفع بوابة قبول؛ رقم الحزمة بقي v0.6.49.

## 6. تشغيل 2026-12-20 — اختبار واجهة الإعداد والبيع أثناء تعطل AI (MVP-AT-01/MVP-AT-13)

- **التغيير:** أُضيف مشروع `tests/Wizz.Presentation.Tests` (bUnit 2.15.2 و`Microsoft.AspNetCore.Mvc.Testing` 10.0.14 وSQLite مؤقتة) بخمسة اختبارات: أربعة لمسار الإعداد والمستخدمين والصلاحيات (`/setup` عبر خادم HTTP حقيقي و`SettingsDashboard` عبر bUnit)، وواحد لمسار البيع عبر `NewSale` بينما خدمات AI كلها ترمي استثناءً إن لُمست. أُصلح كذلك في `Setup.razor` ابتلاع `NavigationException` التي تعيد التوجيه في Static SSR. لم يُغيَّر مخطط ولا migrations ولا حسابات أموال أو مخزون.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (635/635)، و`Wizz.Presentation.Tests` (5/5)؛ المجموع **680/680 ناجحًا، 0 فاشل**.
- **حدود:** اختبارات المكوّنات تعمل بلا متصفح حقيقي و`JSInteropMode.Loose`؛ `/setup` يعمل عبر HTTP حقيقي مع قاعدة SQLite مؤقتة. لا مُثبت لمتصفح فعلي أو JS تفاعلي أو إغلاق كهربائي؛ رقم الحزمة بقي v0.6.49.
