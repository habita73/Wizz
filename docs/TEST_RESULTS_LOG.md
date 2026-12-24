# سجل نتائج التشغيلات الآلية — لقطة أدلة

- **التاريخ:** 2026-12-21 (آخر تشغيل مسجل: 2026-12-24)
- **الحزمة المرجعية:** v0.6.51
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

الفجوات التي أُغلقت محليًا في هذا التاريخ: MVP-AT-12 (بصياغات تمثيلية لا شاملة)، MVP-AT-16، MVP-AT-18 (سجل النتائج المستقل)، MVP-AT-21 (صيغة السنة وتسلسل كل سنة). ما بقي جزئيًا في ذلك التاريخ: MVP-AT-01 (مسار الواجهة الكامل)، MVP-AT-13 (المتصفح أثناء تعطل AI)، MVP-AT-17 (إعادة فتح وحدة مدفوعة بعد التجديد)، MVP-AT-08 (الإغلاق المفاجئ وانقطاع الكهرباء). أُغلق دليل MVP-AT-17 لاحقًا في تشغيل 2026-12-19 أدناه، ثم MVP-AT-01 وMVP-AT-13 في القسم 6، ثم MVP-AT-08 في القسم 7.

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

## 7. تحقق 2026-12-20 — الإغلاق المفاجئ لآلة افتراضية وبقاء البيع (MVP-AT-08)

- **البيئة:** آلة Hyper-V من الجيل الثاني باسم `WizzTest` مثبت عليها Windows 11 Pro تثبيتًا غير مراقب، بذاكرة 4GB و4 vCPU وSecure Boot معطّل؛ بيانات الاختبار اصطناعية على قاعدتي SQLite منفصلتين داخل الضيف `C:\WizzTest\db\`، ولم تُستخدم بيانات تاجر حقيقية.
- **الإجراء:** أداة اختبار مؤقتة مبنية على `CreateSaleUseCase` و`UnitOfWork` و`WizzDbContext` أنشأت قاعدتين بمخزون ابتدائي 10، ثم أجرت في الأولى بيعًا ملتزمًا وفي الثانية بيعًا داخل معاملة مفتوحة غير ملتزمة وأبقت العمليتين حيّتين. عند جهوزية العمليتين أمر المضيف `Stop-VM -Name WizzTest -TurnOff -Force` فقطع تغذية الآلة الافتراضية فورًا، ثم أعيد تشغيلها وأكمل سكربت الضيف التحقق تلقائيًا بعد إقلاع Windows.
- **النتيجة الحرفية:** `commit.db`: `integrity_check=ok`، `foreign_key_check=ok`، `journal_mode=wal`، `salesCount=1`، `salesForOperation=1`، البيع `28643B80-61E7-4543-B7E2-87C121BC64A4`، المخزون 9؛ وإعادة المحاولة بنفس `OperationId` أعادت البيع نفسه (`beforeCount=1`، `afterCount=1`، `sameSale=true`). و`uncommitted.db`: `integrity_check=ok`، `foreign_key_check=ok`، `salesCount=0`، `salesForOperation=0`، المخزون 10؛ وإعادة المحاولة أنشأت بيعًا واحدًا (`f8c6ad5a-9de0-4720-aa6b-4a3204ddab06`) والمخزون 9. السجلات: `D:\WizzVm\host-run.log` و`D:\WizzVm\guest-entry.log` و`D:\WizzVm\result.json`.
- **حدود:** تحقق آلي بمسار البيع وقاعدة البيانات، وليس اختبار عدّاد `dotnet test` (بقي 680/680) ولا تشغيل واجهة `Wizz.Presentation` داخل الضيف بعد القطع؛ القطع بأمر Hyper-V على الآلة الافتراضية لا بنزع قابس كهرباء فعلي. لا تغيير كود منتج ولا مخطط ولا حسابات ولا بوابة قبول؛ رقم الحزمة بقي v0.6.49.

## 8. تشغيل 2026-12-20 — بعد إضافة تنبيه الديون القريبة من الاستحقاق

- **التغيير:** أُضيفت قاعدة `GuardianAlertRules.UpcomingDebts` والنوع `GuardianAlertKind.UpcomingDebt` لتنبيه حتمي للعرض فقط على الديون الآجلة المتبقية التي تستحق اليوم أو خلال 3 أيام، وربطها `GuardianAlertService` بنفس قراءة الديون القائمة وبنفس صلاحية إدارة الصندوق (`ManageCashDrawer`). لم يُغيَّر مخطط ولا migrations ولا حسابات أموال أو مخزون ولا واجهة؛ البطاقة الحالية تعرض العنوان والتفصيل والسبب تلقائيًا. أُضيف اختباران اصطناعيان في `GuardianAlertRulesTests` ووُسّع اختبار البيانات الفارغة.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (637/637)، و`Wizz.Presentation.Tests` (5/5)؛ المجموع **682/682 ناجحًا، 0 فاشل** (كان 680).
- **حدود:** لا اختبار في متصفح أو جهاز فعلي لعرض التنبيه (`NEEDS-VALIDATION`)، ولا إشعار خلفي ولا إرسال ولا تعديل بيانات؛ رقم الحزمة بقي v0.6.49.

## 9. تشغيل 2026-12-20 — بعد إضافة نسبة الإتلاف إلى المشتريات في ذاكرة الموردين والإتلاف

- **التغيير:** أُضيف إلى `WasteMemoryInsightDto` الحقلان `PurchasedQuantity` و`WasteRatioPercent`، وتُحسب الكميات المشتراة لكل صنف من مستندات الشراء `SHR` غير الملغاة داخل نافذة آخر 90 يومًا فقط (مجموع `BaseQuantityDelta` الموجبة)، ثم تُحسب النسبة المئوية مقربة لمنزلة واحدة أو تكون `null` عند غياب المشتريات. وُسّعت بطاقة «ذاكرة الموردين والإتلاف المحلية» لعرض المشتريات والنسبة أو توضيح عدم توفرها. لم يُغيَّر مخطط ولا migrations ولا حسابات أموال أو مخزون ولا إجراء كتابة أو مزامنة. أُضيف اختبار اصطناعي في `SupplierWasteMemoryRulesTests` يتحقق من جمع المشتريات غير الملغاة داخل النافذة، وتجاهل الملغى والقديم، ومن النسب (20% و33.3%).
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (638/638)، و`Wizz.Presentation.Tests` (5/5)؛ المجموع **683/683 ناجحًا، 0 فاشل** (كان 682).
- **حدود:** عرض البطاقة والنسبة في متصفح أو جهاز فعلي `NEEDS-VALIDATION`، والنسبة وصفية من المستندات المسجلة فقط ولا تشمل تأخر الموردين أو الموسمية؛ رقم الحزمة بقي v0.6.49.

## 10. تشغيل 2026-12-20 — بعد إضافة قيمة خسارة الإتلاف المقدرة وحجب التكلفة بصلاحية عرض التكلفة

- **التغيير:** أُضيف إلى `WasteMemoryInsightDto` الحقل الاختياري `EstimatedLossValue` يُحسب لحظيًا = الكمية المتلفة × متوسط تكلفة الشراء المرجّح لكل صنف من مستندات الشراء `SHR` غير الملغاة داخل نافذة آخر 90 يومًا (مجموع `LineCost` ÷ مجموع `BaseQuantityDelta` الموجبة)، مقربًا لمنزلتين، أو `null` عند غياب المشتريات. صار `SupplierWasteMemoryService.GetAsync(bool includeCosts)` و`SupplierWasteMemoryRules.Build(..., includeCosts)` يحجبان تكلفة المورد وقيمة الخسارة إلى `null` عند غياب صلاحية `ViewPurchaseCosts`، وتعرض البطاقة «تكلفة الشراء مخفية لعدم صلاحية عرض التكلفة.» بدل الأرقام. لم يُغيَّر مخطط ولا migrations ولا حسابات أموال أو مخزون، والقيمة لا تُخزَّن. أُضيفت 3 اختبارات اصطناعية في `SupplierWasteMemoryRulesTests` (المتوسط المرجّح 10×10 + 5×20 وكمية متلفة 3 = 40.00 مع تجاهل الملغى والقديم، وغياب المشتريات يعطي `null`، وحجب التكلفة عند غياب الصلاحية) واختباران لمكوّن البطاقة في `SupplierWasteMemoryPanelUiTests` (المدير يرى القيمة 20.00 وتكلفة الشراء 100.00، والكاشير لا يرى أي تكلفة).
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (641/641)، و`Wizz.Presentation.Tests` (7/7)؛ المجموع **688/688 ناجحًا، 0 فاشل** (كان 683).
- **حدود:** عرض البطاقة والقيمة في متصفح أو جهاز فعلي `NEEDS-VALIDATION`، والقيمة تقديرية بمتوسط الشراء ولا تتبع حصة محددة بعد، والتقرير المحاسبي الرسمي للأرباح والخسائر مؤجل؛ رقم الحزمة بقي v0.6.49.

## 11. تشغيل 2026-12-20 — بعد إضافة إجمالي قيمة الخسارة المقدرة في الفترة

- **التغيير:** أُضيف إلى `SupplierWasteMemoryDto` الحقلان الاختياريان `TotalEstimatedLossValue` و`UnestimatedWasteProductCount`. يُحسب الإجمالي لحظيًا من جميع الأصناف المتلفة غير الملغاة خلال آخر 90 يومًا (وليس من أعلى 5 المعروضة فقط) بجمع القيم المقدرة لكل صنف، ويُقرّب لمنزلتين، ويكون `null` عند غياب صلاحية `ViewPurchaseCosts` أو عند عدم وجود أي صنف متلف له مشتريات مسجلة. تعرض بطاقة «ذاكرة الموردين والإتلاف المحلية» أعلى قائمة الإتلاف «إجمالي قيمة الخسارة المقدرة في الفترة (بسعر الشراء)» مع تنبيه بعدد الأصناف غير المشمولة إن وُجدت، أو «غير متاح»، وتُخفيه عن الكاشير. لم يُغيَّر مخطط ولا migrations ولا حسابات أموال أو مخزون، والإجمالي لا يُخزَّن. أُضيف اختبار اصطناعي في `SupplierWasteMemoryRulesTests` يثبت أن الإجمالي 60.00 لستة أصناف مع عرض صنف واحد فقط (`maxWaste: 1`)، وتوسعت assertions اختبارات الحجب والقيمة، واختبارات `SupplierWasteMemoryPanelUiTests` لظهور الإجمالي للمدير وحجبه عن الكاشير.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (642/642)، و`Wizz.Presentation.Tests` (7/7)؛ المجموع **689/689 ناجحًا، 0 فاشل** (كان 688).
- **حدود:** عرض الإجمالي في متصفح أو جهاز فعلي `NEEDS-VALIDATION`، والإجمالي تقديري بمتوسط الشراء ولا يغطي الأصناف بلا مشتريات مسجلة في الفترة، والتقرير المحاسبي الرسمي مؤجل؛ رقم الحزمة بقي v0.6.49.

## 12. تشغيل 2026-12-20 — بعد إضافة صلاحية عرض تقدير الربح والخسارة (Claims + Roles)

- **التغيير:** أُضيفت الصلاحية `Permission.ViewProfitLoss = 15` إلى مصفوفة الأدوار، وتُمنح للمدير والمدير العام فقط دون الكاشير. تُصدر `UserClaimsFactory` مطالبة `Permission:ViewProfitLoss` تلقائيًا عند الدخول، وتُبنى سياسة `Permission:ViewProfitLoss` من نفس الثوابت. صار عرض قيمة الخسارة المقدرة وإجماليها في بطاقة ذاكرة الموردين والإتلاف يتطلب صلاحيتي `ViewPurchaseCosts` و`ViewProfitLoss` معًا، وتُمرَّر النتيجتان إلى `SupplierWasteMemoryService.GetAsync(includeCosts, includeProfitLoss)` وتُصفَّر القيم إلى `null` داخل القواعد عند غياب الإذن. تكلفة الشراء وحدها تبقى تحت `ViewPurchaseCosts`. أُضيف اختبار حجب التقدير مع إظهار تكلفة الشراء في `SupplierWasteMemoryRulesTests`، واختبار منح الصلاحية للمدير والمدير العام فقط في `Phase3PermissionTests`، واختبار إصدار المطالبة حسب الدور في `SupplierWasteMemoryPanelUiTests`، وحُدّث نص الحجب في اختبار الكاشير.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (644/644)، و`Wizz.Presentation.Tests` (8/8)؛ المجموع **692/692 ناجحًا، 0 فاشل** (كان 689).
- **حدود:** لا تغيير في المخطط أو migrations أو حسابات المال/المخزون، ولا تقرير أرباح وخسائر رسمي؛ عرض البطاقة في متصفح أو جهاز فعلي `NEEDS-VALIDATION`؛ رقم الحزمة بقي v0.6.49.

## 13. تشغيل 2026-12-20 — تقرير الأرباح والخسائر التقديري في `/reports` (D-44)

- **التغيير:** أُضيف تقرير تقديري محسوب لحظيًا من المستندات القائمة دون جدول جديد أو migration: `ProfitLossReportDto` وسطور الأصناف والإتلاف، وقواعد `ProfitLossRules.Build` التي تحسب صافي المبيعات من غير الملغى، وتكلفة المبيعات المقدرة = الكمية الصافية بالوحدة الأساسية × متوسط تكلفة الشراء المرجّح من مستندات `SHR` غير الملغاة خلال 90 يومًا المنتهية بتاريخ نهاية الفترة، والربح الإجمالي المقدر، وخسارة الإتلاف المقدرة، والنتيجة التقديرية. المرتجعات `MRB` مخزونية فقط فتُخصم كمياتها من الكمية المبيعة لأغراض التكلفة دون تغيير الإيراد، والخدمات مستبعدة من التكلفة، والصنف بلا مشتريات يجعل الإجماليات «غير متاح» مع عدّاد. حالة الاستخدام `GetProfitLossReportUseCase` تفلتر المبيعات بالتاريخ التجاري للمتجر وتقرأ المستندات القائمة، وتظهر قيمها في `ReportsDashboard` وتُصدَّر عبر `ReportExportService.BuildProfitLoss` فقط لمن يملك `ViewProfitLoss` و`ViewPurchaseCosts` معًا؛ القواعد والتصدير يحجبان المبالغ إلى `null` أو أعداد فقط عند غياب الصلاحية. أُضيفت 6 اختبارات قواعد اصطناعية في `ProfitLossRulesTests`، و3 اختبارات تصدير في `ReportExportServiceTests`، واختبار حالة استخدام تكاملي في `Phase3CashAndPurchasesTests`، واختبار واجهة bUnit في `ReportsDashboardProfitLossUiTests` (11 اختبارًا جديدًا).
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (654/654)، و`Wizz.Presentation.Tests` (9/9)؛ المجموع **703/703 ناجحًا، 0 فاشل** (كان 692).
- **حدود:** التقرير تقديري تشغيلي وليس تقريرًا محاسبيًا رسميًا؛ لا يشمل ضريبة القيمة المضافة ولا المصاريف التشغيلية الأخرى خارج الإتلاف ولا تقييم المخزون المتبقي؛ عرض الشاشة والتصدير في متصفح أو جهاز فعلي `NEEDS-VALIDATION`؛ لا تغيير في المخطط أو migrations أو حسابات المبيعات/المخزون؛ رقم الحزمة بقي v0.6.49.

## 14. تشغيل 2026-12-20 — تحقق فعلي في متصفح من تقرير الأرباح والخسائر وإصلاح تباين صف النتيجة

- **التغيير:** بعد التحقق الفعلي في متصفح من عرض تقرير الأرباح والخسائر التقديري في `/reports`، اكتُشف أن صف «النتيجة التقديرية بعد الإتلاف» يستخدم الصنف `table-primary` الذي لم يكن مخصصًا للسمة الداكنة في `site.css`، فظهر بخلفية زرقاء فاتحة ونص فاتح ضعيف التباين. أُضيف `.table-primary` إلى مجموعة أصناف الجداول المخصصة للسمة (خلفية `var(--wizz-primary-light)` ونص `var(--wizz-text)`) في `src/Wizz.Presentation/Wizz.Presentation/wwwroot/css/site.css`، دون أي تغيير في منطق الحساب أو المخطط أو migrations أو الحسابات. كما حُدّثت أرقام الاختبارات القديمة في `README.md` (654 تكامل، 9 واجهة) ومزامنة `docs/MVP_ACCEPTANCE_EVIDENCE.md` (القسم 10.4).
- **التحقق الفعلي في المتصفح:** شُغّل `Wizz.Presentation` على `http://127.0.0.1:5199` بقاعدة SQLite اصطناعية منفصلة في مجلد مؤقت، وأُنشئت فيها بيانات عبر حالات الاستخدام الفعلية (شراء 25 كجم بـ100.00 د.ج/كجم، بيع 10 كجم بـ150.00 د.ج/كجم، إتلاف 2 كجم). فُتحت `/reports` في Chromium المدمج في OpenCode Desktop، واختير «الأرباح والخسائر (تقديري)» ثم «تحديث»، فظهرت: صافي المبيعات 1,500.00 د.ج، تكلفة المبيعات المقدرة 1,000.00 د.ج، الربح الإجمالي المقدر 500.00 د.ج، خسارة الإتلاف المقدرة 200.00 د.ج، النتيجة التقديرية بعد الإتلاف 300.00 د.ج، وتفصيل الصنف والإتلاف؛ والعرض العربي RTL سليم. بعد إصلاح CSS وإعادة تحميل الصفحة صار لون خلفية صف النتيجة `rgba(0, 120, 212, 0.15)` والنص فاتحًا مقروءًا.
- **الأوامر:** `dotnet build Wizz.sln --no-restore --nologo -v q` ثم `dotnet test Wizz.sln --no-build --nologo -v q`.
- **النتيجة الحرفية:** `Passed!` مع `Failed: 0` و`Skipped: 0` لـ`Wizz.Domain.Tests` (40/40)، و`Wizz.Integration.Tests` (654/654)، و`Wizz.Presentation.Tests` (9/9)؛ المجموع **703/703 ناجحًا، 0 فاشل**.
- **حدود:** التحقق في Chromium المدمج مع قاعدة بيانات اصطناعية على المنفذ 5199، لا على Edge أو جهاز التاجر ولا طابعة/قارئ فعليين، ولم يُختبر حساب الكاشير في المتصفح (حجب التقرير عنه مغطى باختبارات bUnit). لم تُرفع أي بوابة ولم تتغير أي حالة معيار قبول؛ رقم الحزمة بقي v0.6.49.

## 15. تشغيل 2026-12-20 — إصلاح مسار الفحص الآلي محليًا وحزمة تجربة محلية وقائمة فحص ميداني

- **تشخيص تعطل GitHub Actions:** آخر 100 تشغيل في المستودع فاشلة، وتشخيص أحدث تشغيل يعرض التعليق الحرفي: «The job was not started because your account is locked due to a billing issue.» السبب على مستوى حساب GitHub وليس في ملف سير العمل، ولا يمكن إصلاحه من داخل المستودع؛ يحتاج Farid إلى معالجة حالة الفوترة في GitHub. لذلك لم يُتحقق من تشغيل GitHub Actions فعليًا بعد.
- **إصلاحات سير العمل المطلوبة ليعمل عند رفع قفل الحساب:** في `.github/workflows/ci.yml` نُقلت مهمتا `build-and-test` و`code-analysis` إلى `windows-latest` مع ضبط `defaults.run.shell: bash` لأن المشروع يستهدف `net10.0-windows10.0.19041.0`، وأُزيل `cache: true` من `actions/setup-dotnet` لعدم وجود `packages.lock.json` في المستودع (كان سيفشل في خطوة التهيئة). وفي `Directory.Packages.props` رُفعت حزم ASP.NET Core/Blazor و`Microsoft.AspNetCore.Mvc.Testing` من 10.0.14 إلى 10.0.16 لترحيل الثغرة `GHSA-rqwp-67g9-2w53` في `Microsoft.Extensions.Validation` (كانت تنتج تحذير NU1903 عالي الخطورة). وأُصلحت 5 تحذيرات CS8602 في `AIChat.razor` و`FreeModelCatalogTests.cs` دون تغيير السلوك. وفي `Wizz.Presentation.csproj` أُضيف `EnableWindowsTargeting=true` ليكون البناء/Publish ممكنًا من غير Windows، مع `GlobalPropertiesToRemove="PublishSingleFile;IncludeNativeLibrariesForSelfExtract"` على مرجع مشروع العميل لأن تمرير خاصية الملف الواحد إلى مشروع Blazor WebAssembly كان يفشل بـ NETSDK1098 أثناء النشر.
- **التحقق المكافئ محليًا لبوابة CI:** `dotnet restore Wizz.sln` ثم `dotnet build Wizz.sln --configuration Release --no-restore --nologo --no-incremental --tl:off`: 0 أخطاء، 0 تحذيرات CS/NU، وتشخيصات SA الفريدة 630 مقابل خط أساس 4919 (أقل فلا كسر للبوابة). `dotnet list Wizz.sln package --vulnerable --include-transitive`: لا حزم ضعيفة. `dotnet test Wizz.sln --configuration Release --no-build --nologo -v q`: ناجح 40 نواة + 654 تكامل + 9 واجهة = **703/703، 0 فاشل**. لم يُختبر ملف سير العمل على عدّاء Linux/Windows فعلي بسبب قفل الفوترة المذكور.
- **حزمة التجربة المحلية:** نُفّذ أمر النشر `dotnet publish src/Wizz.Presentation/Wizz.Presentation/Wizz.Presentation.csproj --configuration Release --runtime win-x64 --self-contained true --output ./publish/win-x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true` بنجاح، وأُضيف إلى المجلد `Start-Wizz-Trial.cmd` و`TRIAL-README.txt`، ثم ضُغطت إلى `publish/wizz-win-x64-v0.6.49-trial.zip` (146.2 ميغابايت، 333 ملفًا، SHA-256: `8f00c951c0c33cb1cd1550fc7416571f57462bf05bab52db8a07f0a3fd4d0b8a`). `publish/` غير متتبع في Git.
- **تحقق الحزمة بعد فك الضغط:** فُكّت الحزمة إلى مجلد مؤقت وشُغّل الملف التنفيذي ومجلد العمل هو مجلد الحزمة مع قاعدة بيانات اصطناعية جديدة؛ استجاب `/setup` بالرمز 200 وظهر نموذج أول تشغيل، وخُدم `site.css` (76,548 بايت) و`_framework/blazor.web.js` (200,648 بايت) بالحجم الصحيح. كما أُعيد تشغيل الحزمة بقاعدة `wizz-browser-check.db` الاصطناعية وفتح المتصفح: جرى تسجيل الدخول وفتح `/reports` واختيار «الأرباح والخسائر (تقديري)» والضغط على «تحديث»، فظهرت القيم نفسها (صافي 1,500.00، تكلفة 1,000.00، ربح إجمالي 500.00، خسارة إتلاف 200.00، النتيجة 300.00 د.ج) وكان التفاعل سليمًا. اكتُشف أثناء ذلك شرط تشغيلي: إذا شُغّل الملف التنفيذي من مجلد عمل مختلف عن مجلد الحزمة تُخدم الملفات الساكنة فارغة وتتعطل التفاعلية؛ لذا يضبط المشغّل مجلد العمل تلقائيًا ووُثّق الشرط.
- **قائمة الفحص الميداني:** أُنشئ `docs/FIELD_TRIAL_CHECKLIST.md` (حالة `PROPOSED — FIELD TRIAL AID`) بخطوات التجربة العشرين وقواعد السلامة والخصوصية ومعايير النجاح والحدود؛ لا تغيّر حالة أي بوابة أو معيار قبول.
- **حدود:** لم يُختبر على جهاز Windows نظيف ولا بمثبّت رسمي ولا بطابعة/قارئ فعليين ولا بمراجعة قانونية/ضريبية؛ تلك تبقى `NEEDS-VALIDATION` وتحتاج Farid أو مختصًا. رقم الحزمة بقي v0.6.49 ولم تُرفع أي بوابة.

## 16. تشغيل 2026-12-20 — تحقق الحزمة التجريبية على جهاز Hyper-V بنظام Windows 11 نظيف

- **البيئة:** الجهاز الافتراضي الموجود للتجريب `WizzTest` (Hyper-V، الجيل 2، Windows 11 Pro الإصدار 10.0.26300، 4 أنوية و4 غيغابايت) بلا .NET مثبّت فيه. وُصل محوّله بشبكة `Default Switch` وحصل على العنوان 172.22.185.242، وأُوقف الجهاز بعد الفحص.
- **نقل الحزمة والتحقق من سلامتها:** نُسخت `publish/wizz-win-x64-v0.6.49-trial.zip` إلى الجهاز (146.2 ميغابايت خلال 15.8 ثانية) وبصمة SHA-256 داخل الجهاز طابقت البصمة على المضيف: `8f00c951c0c33cb1cd1550fc7416571f57462bf05bab52db8a07f0a3fd4d0b8a`. فُكّت إلى `C:\WizzTrial\app` في 4.1 ثانية وظهرت 333 ملفًا مع `Wizz.Presentation.exe` و`Start-Wizz-Trial.cmd` و`TRIAL-README.txt` وحجم `site.css` ‎76,548 بايتًا.
- **التشغيل وأول تشغيل:** شُغّل الملف التنفيذي بمجلد عمل هو مجلد الحزمة على `0.0.0.0:5183` (مع إضافة قاعدة جدار حماية مؤقتة للمنفذ). أعاد `/setup` الرمز 200 مع نموذج أول تشغيل، وأُنشئ حساب مدير اصطناعي (`vmadmin`) ودخل تلقائيًا إلى لوحة التحكم، وظهرت لوحة التحكم بالعربية وRTL. ثم فُتح `/reports` واختير «الأرباح والخسائر (تقديري)» وأُحدث التقرير فظهرت كل البنود (صافي المبيعات، تكلفة المبيعات، الربح الإجمالي، خسارة الإتلاف، النتيجة، التفصيلات) بقيم 0,00 د.ج وعدادات 0 دون أخطاء، وظهرت رسالتا «لا توجد مبيعات مخزنية» و«لا يوجد إتلاف مسجل».
- **التحقق من المتصفح:** جرى التفاعل من متصفح OpenCode على المضيف عبر الشبكة الداخلية للجهاز (172.22.185.242:5183)، لا من متصفح داخل الجهاز. ملفا `site.css` و`_framework/blazor.web.js` خُدما بالحجم الصحيح (76,548 و200,648 بايتًا).
- **إعادة التشغيل والثبات:** أُوقف التطبيق وشُغّل عبر `Start-Wizz-Trial.cmd` كما هو موثق؛ عمل التطبيق على `127.0.0.1:5183` واستجابت صفحة الدخول بالرمز 200. ثم أُعيد تشغيله على `0.0.0.0:5183`، وزيارة `/setup` بعد التهيئة أعادت التوجيه إلى لوحة التحكم، وبعد تسجيل الخروج نجح الدخول من جديد باسم `vmadmin` (بيانات المدير محفوظة في `wizz.db`). لم يظهر أي خطأ في سجلات الخطأ القياسية.
- **العمل دون شبكة:** عُطّل محوّل الشبكة داخل الجهاز (زال عنوان IP)، وبقي التطبيق حيًا وخدم `/login` بالرمز 200 و`site.css` بحجم 76,548 بايتًا؛ ثم أُعيد تفعيل المحوّل وعاد العنوان. هذا يثبت عدم اعتماد التشغيل المحلي على الإنترنت، لا أكثر.
- **ما لم يُختبر في الجهاز الافتراضي:** خطوات البيع والشراء والمرتجع والإتلاف والوردية الكاملة من الواجهة، ومتصفح Edge داخل الجهاز، والطابعة والقارئ الفعليان، والمثبّت الموقّع. لم تُغيَّر حالة أي بوابة أو معيار قبول، ورقم الحزمة بقي v0.6.49. الملفات المصاحبة: `docs/FIELD_TRIAL_CHECKLIST.md` حُدّثت بنتيجة الجهاز الافتراضي. لم يُنفَّذ push لهذا التحديث؛ GitHub يبقى للمستودع وإدارة النسخ فقط.

## 17. تشغيل 2026-12-21 — نتيجة التجربة المحلية، إظهار المرتجع والإتلاف في الواجهة، صفحة الخطأ العربية، واختبارات الواجهة

- **نتيجة التجربة المحلية والفجوة المكتشفة:** أثناء تجربة محلية ببيانات اصطناعية على نسخة Windows، كانت مسارات البيع والشراء والمخزون والمستندات والتقارير تعمل وفق الاختبارات القائمة (703/703 قبل التعديل)، لكن الواجهة لم تكن تُظهر إجراءين موجودين في حالات الاستخدام والاختبارات: زر «مرتجع» في سجل المبيعات لإنشاء مستند `MRB`، وزر «تسجيل إتلاف» في شاشة المنتجات لإنشاء مستند `ITL`. كذلك كانت صفحة `/Error` المستهدفة بـ`UseExceptionHandler("/Error")` لا تزال قالب الإطار الإنجليزي الافتراضي بلا تخطيط ولا سمة («An error occurred while processing your request» و«Development Mode»). سُجّلت هذه الفجوة هنا وفي `docs/FIELD_TRIAL_CHECKLIST.md` قبل سدّها.
- **الإذن والتنفيذ:** بأمر Farid الصريح «جيد نفذ النقاط الثلاث...» نُفذ ضمن نطاق نقطة الواجهة وصفحة الخطأ فقط، دون أي تغيير في المخطط أو migrations أو حسابات الأموال أو المخزون:
  - `Error.razor`: صفحة عربية كاملة باستخدام `AuthLayout` و`[AllowAnonymous]`، عنوان «حدث خطأ غير متوقع»، تطمين بعدم حذف البيانات، زرا «العودة إلى الرئيسية» و«فتح شاشة البيع»، ورقم مرجع الدعم عند توفره فقط؛ بلا تفاصيل استثناء ولا ذكر Development Mode.
  - `SalesHistory.razor`: زر مرتجع داخل `AuthorizeView Policy="ModifySale"` للبيع المكتمل، ونافذة تجمع الأصناف المخزنية بالمنتج والوحدة مع الكمية المباعة وحقل كمية مرتجعة وسبب إلزامي، وتنبيه بأن المستند `MRB` بلا ردّ نقدي، ثم استدعاء `CreateSalesReturnUseCase` وتسجيل `SalesReturnCreated` وإظهار رقم المستند وإعادة تحميل السجل. صلاحية `ModifySale` تُفحص مرة أخرى داخل المعالج.
  - `ProductsList.razor`: زر «تسجيل إتلاف» داخل `AuthorizeView Policy="ManageProducts"` للمنتجات غير الخدمية، ونافذة لاختيار وحدة الكمية والكمية والسبب الإلزامي مع عرض الرصيد الحالي وتنبيه أن المستند `ITL` يخصم المخزون، ثم استدعاء `RecordWasteUseCase` وتسجيل `WasteRecorded` وإظهار رقم المستند وإعادة تحميل المنتجات. تُرفض الخدمات وتعطيل تتبع المخزون، وتُفحص الصلاحية داخل المعالج.
  - `AuditLog.cs`: إضافة `SalesReturnCreated = 32` و`WasteRecorded = 33` (قيم `int`؛ لا migration).
  - `SaleRepository.GetByDateRangeAsync`: تضمين `Product` و`Unit` لبنود البيع لعرض أسمائهما في نافذة المرتجع.
  - `PresentationTestSupport.cs`: تسجيل حالات الاستخدام اللازمة في مضيف اختبارات الواجهة.
- **الاختبارات الجديدة:** `tests/Wizz.Presentation.Tests/InventoryActionsUiTests.cs` بخمسة اختبارات: صفحة الخطأ عربية بلا Development Mode، مسار المدير للمرتجع (إضافة رصيد + مستند `MRB-` + تدقيق + تنبيه برقم المستند)، إخفاء زر المرتجع عن الكاشير، مسار المدير للإتلاف (خصم المخزون + مستند `ITL-` + تدقيق)، إخفاء الإتلاف والجرد عن الكاشير.
- **الأوامر والنتيجة الحرفية:** `dotnet build Wizz.sln -c Release --no-restore` = 0 أخطاء؛ `dotnet test Wizz.sln -c Release --no-build` = `Wizz.Domain.Tests` 40/40، `Wizz.Integration.Tests` 654/654، `Wizz.Presentation.Tests` 14/14؛ المجموع **708/708 ناجحًا، 0 فاشل** (كان 703).
- **الحزمة التجريبية v0.6.50:** أُعيد النشر المحلي إلى `publish/win-x64` وضُغط إلى `publish/wizz-win-x64-v0.6.50-trial.zip` (146.2 ميغابايت، 333 ملفًا، SHA-256: `0f05503783121239b36484f7b0c06f2f25440332a3aa40075b3cce05a44b5d92`). فُكّت نسخة مؤقتة منه محليًا وشُغّلت: `/Error` أعاد 200 بنص عربي بلا Development Mode، و`/setup` أعاد 200، و`site.css` خُدم بحجم 76,548 بايت.
- **حدود:** اختبارات الواجهة الجديدة تعمل بـbUnit و`JSInteropMode.Loose` بلا متصفح حقيقي؛ والتحقق الفعلي من الأزرار والنوافذ وصفحة الخطأ في المتصفح على الجهاز الافتراضي يُسجَّل في القسم التالي بعد إجرائه. لم تُرفع أي بوابة ولم تتغير حالة أي معيار قبول.

## 18. تشغيل 2026-12-21 — تحقق الحزمة v0.6.50 على جهاز Hyper-V (بيع، شراء، مرتجع، إتلاف، صفحة الخطأ، صلاحيات الكاشير)

- **البيئة:** الجهاز الافتراضي `WizzTest` (Hyper-V، الجيل 2، Windows 11 Pro الإصدار 10.0.26300، 4 أنوية و4 غيغابايت) بلا .NET مثبّت فيه. وُصل محوّله بشبكة `Default Switch` وحصل على العنوان 172.22.185.242، وأُغلق الجهاز بعد الفحص.
- **نقل الحزمة والتحقق من سلامتها:** نُسخت `publish/wizz-win-x64-v0.6.50-trial.zip` (153,261,087 بايت) إلى الجهاز خلال 15.9 ثانية، وبصمة SHA-256 داخل الجهاز طابقت بصمة المضيف: `0f05503783121239b36484f7b0c06f2f25440332a3aa40075b3cce05a44b5d92`. فُكّت إلى `C:\WizzTrial\app` في 4.2 ثانية وظهرت 333 ملفًا مع `Wizz.Presentation.exe` و`Start-Wizz-Trial.cmd` و`TRIAL-README.txt` وحجم `site.css` 76,548 بايتًا.
- **التشغيل والمتصفح:** أُضيفت قاعدة جدار حماية مؤقتة للمنفذ 5183، وشُغّل الملف التنفيذي بمجلد عمل هو مجلد الحزمة على `0.0.0.0:5183`. جرى التفاعل من متصفح المضيف (Chromium المدمج في OpenCode Desktop) عبر `http://172.22.185.242:5183`: أعاد `/setup` الرمز 200، وأُنشئ مدير اصطناعي `vmadmin2` («مدير الجهاز التجريبي») ودخل تلقائيًا إلى لوحة التحكم العربية RTL. وفي تبويب آخر أعاد `/Error` الرمز 200 بالعنوان «حدث خطأ غير متوقع» ورسالة الطمأنة وزرّي «العودة إلى الرئيسية» و«فتح شاشة البيع» ورقم مرجع الدعم، بلا أي ذكر لـDevelopment Mode ولا تفاصيل استثناء.
- **الحركات المنفذة فعليًا من الواجهة (بيانات اصطناعية):**
  - جرد مخزون «أرز» (`GROCERY-003`) إلى 20 كيسًا بسبب «جرد افتتاحي اصطناعي» → «تم تحديث المخزون وتسجيل الحركة» ومستند `JRD-2026-0001` (0←20).
  - إتلاف 3 أكياس من «أرز» بسبب «كسر تجريبي اصطناعي» → تنبيه «تم تسجيل الإتلاف ITL-2026-0001 للمنتج أرز وتحديث المخزون.» والمخزون 20←17 ومستند `ITL-2026-0001` (‎-3‎) وتدقيق `Action=33`.
  - بيع 1 «أرز» بـ180.00 د.ج نقدًا ودفع كامل 180.00 → «تم البيع بنجاح — الإجمالي 180,00 د.ج» والبيع `D923C453` ظهر في `/sales/history` بأزرار الإدارة ومنها «مرتجع»؛ وفي `/products` ظهر لمدير النظام زرا «تسجيل إتلاف» و«جرد المخزون».
  - محاولة مرتجع داخل الوردية المفتوحة رُفضت: «البيع داخل نافذة التعديل — استخدم تعديل البيع أو إلغاءه بدل المرتجع» (القاعدة تعمل). ثم أُغلقت الوردية من `/cash` بالنقد المعدود 180.00 مقابل متوقع 180.00 (فرق 0.00) وظهرت حالتها «مغلقة/مغلق».
  - مرتجع بكمية 2 رُفض: «كمية المرتجع تتجاوز المتبقي للبيع من المنتج: أرز». ثم مرتجع كمية 1 بسبب «الزبون أرجع كيس أرز تجريبي» → «تم تسجيل المرتجع MRB-2026-0001 وإعادة الكميات إلى المخزون.» وبقي إجمالي البيع 180.00 ومدفوعه 180.00 دون تغيير (بلا ردّ نقدي). المخزون كان 16 قبل المرتجع (20 − 3 إتلاف − 1 بيع) فصار 17.
  - إنشاء منتج «شاي تجريبي اصطناعي» (`TEST-0001`، الوحدة قطعة، سعر تجزئة 250.00 وجملة 200.00) ثم شراء 5 قطع بسعر 200.00 من «مورد تجريبي اصطناعي» برقم فاتورة `INV-TEST-001` → مستند `SHR-2026-0001` بإجمالي 1,000.00 د.ج ومخزون المنتج 0←5.
  - إنشاء كاشير `vmseller2` («كاشير الجهاز التجريبي») ثم الخروج والدخول به: في `/sales/history` لا يظهر زر «مرتجع» إطلاقًا، وفي `/products` لا تظهر أزرار «تسجيل إتلاف» ولا «جرد المخزون» ولا «منتج جديد»، والقائمة الجانبية لا تعرض المشتريات والتقارير والإعدادات.
- **فحص قاعدة البيانات بعد إيقاف التطبيق (نسخة SQLite مأخوذة من الجهاز للقراءة فقط):** مستندات المخزون: `JRD-2026-0001` (أرز 0←20)، `ITL-2026-0001` (أرز 20←17)، `MRB-2026-0001` (أرز 16←17، مرتبط بالبيع `D923C453` وبسببه)، `SHR-2026-0001` (شاي 0←5، والمورد ورقم الفاتورة محفوظان)؛ مخزون المنتجين: أرز 17 وشاي 5؛ البيع `D923C453` مكتمل (Status 1) بإجمالي 180 ومدفوع 180 وبلا تغيير، ومرتبط بوردية مُغلقة؛ سجل التدقيق تضمّن Action 32 («مستند المرتجع MRB-2026-0001 — السبب: الزبون أرجع كيس أرز تجريبي») و33 («مستند الإتلاف ITL-2026-0001: 3,00 — السبب: كسر تجريبي اصطناعي») و26 (شراء `SHR-2026-0001` بإجمالي 1.000,00) و17 (جرد) و14 (بيع) و18 (إنشاء منتج)؛ المستخدمون: `vmadmin2` بدور Admin و`vmseller2` بدور Cashier.
- **التنظيف:** أُوقف التطبيق، وحُذفت قاعدة جدار الحماية المؤقتة ومجلد `C:\WizzTrial` من الجهاز، ثم أُغلق الجهاز (State=Off) وفُصل محوّله (`SwitchName` فارغ)، وحُذفت نسخ قاعدة البيانات والملفات المؤقتة من المضيف.
- **حدود:** التحقق من المتصفح جرى من المضيف عبر الشبكة الداخلية لا من متصفح Edge داخل الجهاز؛ لم تُختبر الطباعة ولا القارئ ولا المثبّت الموقّع ولا فتح وردية يدويًا برصيد افتتاحي ولا المراجعة القانونية/الضريبية. لم تتغير حالة أي بوابة أو معيار قبول، ورقم الحزمة/الإصدار بقي v0.6.50؛ التفاصيل الميدانية في `docs/FIELD_TRIAL_CHECKLIST.md`.

## 19. تشغيل 2026-12-23 — تصدير البيانات ZIP/CSV، تنزيل PDF عربي محلي، وعبارة الإيصال غير القانوني

- **الأمر:** `dotnet test Wizz.sln -c Release --nologo -v minimal`.
- **البيئة:** جهاز التطوير (Windows)، .NET 10 (SDK 10.0.405)، البناء `Release`، بيانات اصطناعية فقط وقاعدة SQLite في الذاكرة للاختبارات؛ اختبارات PDF استخدمت Microsoft Edge المثبت محليًا (`C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe`) في وضع headless.
- **النتيجة الحرفية:** `Wizz.Domain.Tests`: `Failed: 0, Passed: 40, Total: 40`؛ `Wizz.Presentation.Tests`: `Failed: 0, Passed: 49, Total: 49`؛ `Wizz.Integration.Tests`: `Failed: 0, Passed: 655, Total: 655`. المجموع **744/744 ناجحًا، 0 فاشل، 0 مخطوط** (كان 737/737: 40 + 45 + 652).
- **التغييرات والاختبارات المضافة (7 اختبارات):**
  - **تصدير البيانات الأساسية (MVP-AT-16):** `IDataExportService` و`DataExportResult` في `Wizz.Application.Abstractions`، و`DataExportService` في `Wizz.Infrastructure.Services` (ZIP فيه `manifest.json` و16 جدول CSV بترميز UTF-8 مع BOM، بلا كلمات مرور أو بصمات أمان أو مفاتيح أجهزة)، وتسجيله في DI، وإضافة `AuditAction.DataExported = 34`، وزر «تصدير البيانات» في بطاقة النسخ الاحتياطي في `SettingsDashboard.razor` بصلاحية `BackupRestore` مع تنزيل عبر `wizzDownloadBase64`. اختبارات: `DataExportServiceTests` (اختباران: سلامة الأرشيف والجداول العربية واستبعاد الأسرار، وتهريب الصيغ والجداول الفارغة)، و`SettingsDataExportUiTests.SettingsDashboard_ExportData_DownloadsReadableZipWithoutSecrets_AndAudits` (bUnit: التحقق من ZIP المنزّل ومن التدقيق).
  - **تنزيل تقرير PDF:** `ReportPdfService` في طبقة العرض (Edge/Chrome headless، بلا اتصال خارجي، مهلة 45 ثانية وتنظيف الملفات المؤقتة)، وتسجيله في `Program.cs` و`PresentationTestSupport.cs`، وإضافة `BuildPdfFileName` في `ReportExportService`، وزر «تنزيل PDF» و`WizzIcon` أيقونة `download` في `ReportsDashboard.razor`. اختبارات: `ReportPdfServiceTests.RenderAsync_WithArabicReportHtml_ProducesRealPdf` و`RenderAsync_RejectsEmptyHtml`، و`ReportsPdfUiTests.ReportsDashboard_ExportPdf_DownloadsRealPdf`؛ تحققت الاختبارات من بايتات PDF فعلية تبدأ بـ`%PDF-` وتنتهي بـ`%%EOF`.
  - **الإيصال غير القانوني (MVP-AT-06):** `ThermalReceiptService.LegalDisclaimer` = «مستند غير قانوني — غير معتمد كفاتورة» ظاهر في مخرجات HTML والنص وTSPL، واختبار `ThermalReceiptServiceTests.ReceiptOutputs_IncludeExplicitNonLegalDisclaimer`.
  - **توثيق:** حُدّثت `README.md` و`docs/MVP_ACCEPTANCE_EVIDENCE.md` (القسم 11) و`docs/DECISIONS_AND_OPEN_GATES.md` (D-45) و`MVP_IMPLEMENTATION_STATUS.md`؛ بلا تغيير مخطط أو migrations أو حزم NuGet.
- **الحدود:** اختبارات PDF تعتمد على وجود Edge/Chrome على جهاز التشغيل؛ اختبارات زر التصدير bUnit بلا متصفح حقيقي؛ التصدير يغطي جداول قاعدة البيانات الأساسية فقط. لم تُرفع أي بوابة: G-05 (المراجعة القانونية/الضريبية) مفتوحة، وانقطاع الإنترنت الحقيقي بقي `DEFERRED` بقرار Farid في 2026-12-17، والتحقق على طابعة حرارية حقيقية مُسقط بقرار Farid في 2026-12-23. رقم الحزمة بقي v0.6.50.

## 20. تشغيل 2026-12-24 — حزمة التثبيت النهائية v0.6.51: تشغيل مخفي، سطر حالة قارئ الباركود، والاستماع الافتراضي على جهاز جديد

- **التغييرات المضمّنة (إضافة إلى القسم 19):**
  - تشغيل خادم Wizz مخفيًا تمامًا عبر `Wizz.vbs` و`Start-Wizz.cmd` (بلا نافذة cmd ولا نافذة خادم)، واختصار «إيقاف Wizz» عبر `Stop-Wizz.vbs`/`Stop-Wizz.cmd`، وتعطيل قائمة الزر الأيمن في واجهة التطبيق مع إبقاء النسخ واللصق في حقول النص (`wwwroot/js/context-menu.js`)، ضمن الالتزام `4a84e97`.
  - سطر حالة حيّ في بطاقة «قارئ الباركود» بالإعدادات يعرض حالة الاستماع وعدد الاتصالات المفتوحة وآخر رمز وصل وساعته وآخر خطأ، ويتحدّث كل ثانيتين؛ اختبار bUnit `SettingsDashboard_ShowsLiveReaderChannelStatus` ضمن الالتزام `fd5f988`.
  - الاستماع المحلي لقارئ الباركود مفعّل افتراضيًا على `127.0.0.1:52000` في `appsettings.json` (`Scanner:TcpPort=52000` و`TcpBind=127.0.0.1` و`Mode=both`) حتى يعمل على جهاز جديد بلا ملف إعدادات محلي؛ أُضيف اختبار `ShippedAppSettings_EnableLocalTcpListenerOn52000`، وضُبط مصنع اختبارات الواجهة على `Scanner:TcpPort=0` لعدم فتح مستمع حقيقي.
  - مساعدان في الحزمة: «ربط ماسح الهاتف (USB)» (`Wizz-PhoneUSB.cmd/.ps1`) يشغّل `adb reverse tcp:52000 tcp:52000` تلقائيًا للهاتف الموصول (ويكتشف adb من PATH ومسارات Android SDK)، ويُستدعى بصمت عند بدء التشغيل؛ و«السماح لقارئ الباركود عبر الشبكة» (`Wizz-Allow-Firewall.cmd/.ps1`) يضيف قاعدة جدار حماية للمنفذ 52000 على الشبكات الخاصة بعد موافقة UAC. وحُدّث `README-AR.txt` بخطوات USB والواي فاي وWindows Sandbox.
- **الأوامر:** `dotnet test Wizz.sln -c Release --nologo -v q`؛ `installer\build-installer.ps1` (الإصدار 0.6.51)؛ تثبيت صامت `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CURRENTUSER`.
- **النتيجة الحرفية:** `Wizz.Domain.Tests`: `Failed: 0, Passed: 40, Total: 40`؛ `Wizz.Presentation.Tests`: `Failed: 0, Passed: 51, Total: 51`؛ `Wizz.Integration.Tests`: `Failed: 0, Passed: 655, Total: 655`. المجموع **746/746 ناجحًا، 0 فاشل، 0 مخطوط** (كان 744/744). `installer\Wizz-PhoneUSB.cmd` أعاد إنشاء النفق للهاتف `46964412` فعليًا بعد إزالته (`adb reverse --list` أظهر `UsbFfs tcp:52000 tcp:52000`)، وظهرت رسالته العربية بترميز سليم؛ وفحص جدار الحماية أعاد «قاعدة جدار الحماية غير موجودة» (`CheckOnly` بلا تغيير).
- **تحقق تشغيل جهاز جديد (بلا ملف إعدادات محلي):** شُغّل `publish\win-x64-full\Wizz.Presentation.exe` على `http://127.0.0.1:5199` مع قاعدة SQLite اصطناعية مؤقتة ومسار `WIZZ_BARCODE_SETTINGS_PATH` غير موجود؛ سجّل السجل `TCP barcode scanner listening on 127.0.0.1:52000` وفتح المنفذ، وأُنشئ مدير اصطناعي عبر `/setup` ثم أُرسل الرمز `TEST-CODE-123` عبر TCP إلى `127.0.0.1:52000`، وأظهرت صفحة `/settings` سطر الحالة: «TCP يستمع على 127.0.0.1:52000 — آخر رمز مستقبَل: TEST-CODE-123 01:01:39». ثم أُوقف التطبيق وحُذف مجلد الاختبار المؤقت.
- **الحزمة والتحقق منها:** `publish\installer\Wizz-Setup-0.6.51-win-x64.exe` (134.6 ميغابايت، SHA-256: `1A2576146C0E82926F29E564F712DBDCA8268349F05C28EF0E5FF8AEB6E9FFD`). ثُبّتت صامتة (ترقية ثم تثبيت نظيف إلى `%LOCALAPPDATA%\Programs\Wizz`) بنجاح؛ تحوي `appsettings.json` بالقيمة `TcpPort: 52000` والمساعدين الجديدين و`README-AR.txt` المحدّث، واختصارات قائمة ابدأ الخمسة ظهرت، وسُجّل الإصدار `0.6.51`. تشغيل عبر `Wizz.vbs` رفع الخدمة بلا نافذة (`MainWindowHandle=0`)، وأعاد `/login` الرمز 200، واستمع المنفذ `52000`، وأعاد `Wizz-PhoneUSB.ps1 -Quiet` تفعيل نفق USB؛ ثم أوقف `Stop-Wizz.vbs` العملية وبقي المنفذ مغلقًا. عند اختبار الترقية على مجلد قديم ظهرت الملفات الجديدة دون المساس بقاعدة البيانات المحلية.
- **الحدود:** لم يُختبر التثبيت على جهاز Windows نظيف بلا VC++ مسبقًا ولا داخل Windows Sandbox مع USB/adb (شبكة Sandbox معزولة ولا ترى USB)؛ المثبّت غير موقّع رقميًا؛ قاعدة جدار الحماية تتطلب موافقة UAC ولم يُنشأ الاستثناء فعليًا في الاختبار غير المسؤول؛ بوابة G-05 والمراجعة القانونية/الضريبية تبقى مفتوحة، والتحقق على طابعة حرارية حقيقية مُسقط، وانقطاع الإنترنت الحقيقي `DEFERRED`؛ لم تتغير أي حالة معيار قبول.
