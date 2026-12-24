<div align="center">

# 🛒 Wizz — نظام نقاط بيع ذكي

**نظام POS حديث، محلي أولاً، عربي RTL، مع مساعد AI — مصمم للتجار في الجزائر والعالم العربي**

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Build Status](https://img.shields.io/github/actions/workflow/status/habita73/wizz/ci.yml?branch=main&logo=github-actions&logoColor=white)](https://github.com/habita73/wizz/actions/workflows/ci.yml)
[![Tests](https://img.shields.io/badge/tests-746%2F746%20passing-brightgreen?logo=xunit&logoColor=white)](https://github.com/habita73/wizz/actions/workflows/ci.yml)
[![Coverage](https://img.shields.io/badge/coverage-coming%20soon-yellow)](https://github.com/habita73/wizz/actions)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?logo=opensourceinitiative&logoColor=white)](LICENSE)
[![GitHub Stars](https://img.shields.io/github/stars/habita73/wizz?style=social)](https://github.com/habita73/wizz/stargazers)
[![GitHub Forks](https://img.shields.io/github/forks/habita73/wizz?style=social)](https://github.com/habita73/wizz/network/members)

[![Arabic RTL](https://img.shields.io/badge/RTL-العربية-green?logo=googletranslate&logoColor=white)](#-العربية-rtl-أصيل)
[![Local First](https://img.shields.io/badge/Local--First-نعم-orange?logo=databricks&logoColor=white)](#-local-first-العمل-بدون-إنترنت)
[![AI Powered](https://img.shields.io/badge/AI-Ollama%20Local-purple?logo=openai&logoColor=white)](#-مساعد-ai-ذكي)
[![Modular](https://img.shields.io/badge/Architecture-Modular%20Monolith-blue?logo=architecture&logoColor=white)](#-معمارية-قابلة-للتوسع)

</div>

---

## 🎯 لماذا Wizz؟

| الميزة | الوصف |
|---|---|
| **🏪 محلي أولاً** | يعمل بالكامل دون إنترنت — البيع لا يتوقف أبداً |
| **🇩🇿 عربي RTL أصيل** | واجهة عربية حقيقية، أرقام عربية، طباعة RTL، دعم اللهجة الجزائرية |
| **🤖 مساعد AI ذكي** | نموذج لغوي محلي (Ollama) — خصوصية تامة، لا بيانات تغادر جهازك |
| **🧩 وحدات قابلة للتوسع** | ابدأ بالبيع فقط، أضف المخزون، العملاء، التقارير لاحقاً |
| **💰 نموذج تجاري عادل** | ترخيص محلي دائم + خدمات سحابية اختيارية، بياناتك ملكك دائماً |
| **🔧 مصمم للجزائر** | أرقام ضريبية، سجل تجاري، دنانير، طابعات حرارية عربية، إجراءات محاسبية محلية |

---

## 🚀 التشغيل السريع (Quick Start)

### المتطلبات
- Windows 10/11 (64-bit)
- [.NET 10.0 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) أو SDK للتطوير
- (اختياري) [Ollama](https://ollama.ai/) للمساعد AI المحلي

### التثبيت للمستخدمين
```bash
# تحميل أحدث إصدار من Releases
# فك الضغط وتشغيل Wizz.exe
```

### التثبيت للمطورين
```bash
# 1. استنساخ
git clone https://github.com/habita73/wizz.git
cd wizz

# 2. استعادة الحزم والبناء
dotnet restore Wizz.sln
dotnet build Wizz.sln --configuration Release

# 3. تشغيل الاختبارات
dotnet test Wizz.sln --configuration Release

# 4. تشغيل التطبيق
cd src/Wizz.Presentation/Wizz.Presentation
dotnet run --configuration Release
```

---

## 🏗️ المعمارية (Architecture)

```
Wizz.sln
├── src/
│   ├── Wizz.Domain/              🧠 النواة المالية + كيانات المجال
│   │   ├── Money, SaleCalculator, SaleLine, SaleTotals
│   │   ├── Product, UnitOfMeasure, Sale, SaleItem
│   │   ├── Store, User, DeviceRegistration, Subscription
│   ├── Wizz.Application/         🎯 حالات الاستخدام، DTOs، واجهات
│   │   ├── UseCases (Sales, Products, Store, Backup, Receipt, AI)
│   │   ├── Abstractions (Repositories, Devices, AI, Backup)
│   │   ├── DTOs, Common (Result, ValidationErrors)
│   ├── Wizz.Infrastructure/      🔧 تنفيذات EF Core، أجهزة، AI، خدمات
│   │   ├── Data (WizzDbContext, Migrations)
│   │   ├── Repositories (Product, Sale, Store, User, UnitOfWork)
│   │   ├── Devices (MockScanner, MockPrinter)
│   │   ├── AI (LocalLlmProvider/Ollama, AiToolRegistry)
│   │   ├── Services (BackupService, DataExportService)
│   │   └── Extensions (DI Registration)
│   └── Wizz.Presentation/        🖥️ Blazor Web App (Windows-hosted)
│       ├── Pages (Sales, Products, Reports, Settings, AI)
│       ├── Components (RTL Layout, Arabic Inputs)
│       └── wwwroot (Assets, JS Interop)
└── tests/
    ├── Wizz.Domain.Tests/        ✅ 40 اختبار للنواة المالية
    ├── Wizz.Integration.Tests/   ✅ 655 اختبار تكامل (بيع، آجل، إيصال، SQLite، نسخ احتياطي، مستندات مخزون، وردية كاشير ومرتجع، صندوق ومشتريات، تقرير أرباح وخسائر تقديري، تنبيهات ومذكرات محلية للعرض، منع تكرار الباركود، منع تكرار البيع عند إعادة المحاولة (مفتاح العملية محفوظ في المتصفح أيضًا)، بقاء البيع النقدي والآجل بعد إغلاق الاتصال وإعادة فتحه، تصدير البيانات الأساسية ZIP/CSV بلا أسرار، وتحقق ميداني من إيقاف الخادم المحلي وإعادة تشغيله)
    └── Wizz.Presentation.Tests/  ✅ 49 اختبار واجهة (مسار /setup عبر HTTP حقيقي، إعدادات المتجر والمستخدمين والصلاحيات، ومسار البيع أثناء تعطل خدمات AI، وعرض تقرير الأرباح والخسائر التقديري وحجبه عن غير المصرح لهم، وإظهار المرتجع والإتلاف وإخفاؤهما عن الكاشير، وصفحة الخطأ العربية، وزر تصدير البيانات ZIP، وتوليد تقرير PDF عربي فعليًا عبر Edge/Chrome headless)
```

### التحقق من التوثيق
- `pwsh -File tools/verify-docs-manifest.ps1` يفحص `MANIFEST.json` وسلسلة ملفات الحزمة (وجود الملفات، الأحجام، بصمات SHA-256، تسجيل الحزم، وتطابق الإصدار) دون تعديل أي ملف.
- لقطة أدلة قبول نطاق MVP: `docs/MVP_ACCEPTANCE_EVIDENCE.md` — حالة `PROPOSED`، لا تغيّر أي بوابة.
- قائمة الفحص الميداني للتجربة مع تاجر تجريبي: `docs/FIELD_TRIAL_CHECKLIST.md` — حالة `PROPOSED`، أداة تشغيل ولا تغيّر حالة أي بوابة أو معيار.

### المبادئ المعمارية
- **Modular Monolith**: حدود واضحة بين الطبقات، قابل للاستخراج لخدمات مستقبلاً
- **Dependency Inversion**: الطبقات العليا تعرف واجهات، التنفيذات في Infrastructure
- **Clean Architecture**: Domain لا يعتمد على شيء، Application يعتمد على Domain فقط
- **Local-First**: لا اعتماد على شبكة، قاعدة بيانات ملف واحد (SQLite)
- **AI via Tools**: النموذج لا يصل لقاعدة البيانات مباشرة، يستخدم أدوات محددة بواجهات

---

## ✨ الميزات الأساسية (MVP - P0)

### 💰 النواة المالية (مختبرة: 40/40 اختبار)
- حسابات نقدية دقيقة (`decimal`، منزلتان عشريتان، `MidpointRounding.AwayFromZero`)
- سطر بيع بصفر مقبول مع تنبيه غير مانع
- منتجات مجانية (سعر > 0، إجمالي = 0 بعد تقريب)
- خصم ثابت على كامل البيع (لا نسبة مئوية)
- مدفوع/باقي في طبقة مستقلة عن النواة

### 🏪 إدارة المتجر والمنتجات
- متجر واحد، مستخدمون (كاشير/مدير/أدمن)، صلاحيات مبنية على الأدوار
- منتجات/خدمات: سعر تجزئة + جملة، وحدات متعددة (كيس↔كجم)، باركود
- بحث سريع، منع تكرار الباركود

### 🧾 عملية البيع
- سطور متعددة، إجماليات فورية، خصم، مدفوع/باقي، بيع آجل اختياري
- إيصال أساسي مع حقول قانونية دنيا (قابلة للتوسع)
- تصحيح/إلغاء موثق (يحفظ الأصل + الأثر + السبب + الفاعل)

### 💾 البيانات والنسخ الاحتياطي
- SQLite محلي (ملف واحد، نسخ/استعادة بنسخ الملف)
- نسخ احتياطي آلي/يدوي، استعادة في بيئة منفصلة للتحقق
- تصدير البيانات الأساسية من الإعدادات: أرشيف ZIP فيه جداول CSV بترميز UTF-8 (تُقرأ العربية في Excel) و`manifest.json`، بلا كلمات مرور أو بصمات أمان أو مفاتيح أجهزة، ومقيَّد بصلاحية إدارة النسخ والاستعادة
- تنزيل تقارير PDF عربية محليًا عبر Edge/Chrome في الوضع الخفي (بلا خدمة خارجية)
- تدقيق (Audit Trail) للعمليات الحساسة

### 🔐 الأمان والمصادقة
- دخول بكوكيز على جدول المستخدمين، تجزئة كلمات المرور PBKDF2-SHA256 مع ملح لكل كلمة
- بصمة أمان تُبطل الجلسات فور تغيير كلمة المرور/الدور/التعطيل
- سياسات صلاحيات على الصفحات ودوال العمليات، وقفل مؤقت بعد محاولات دخول فاشلة
- إعداد أول تشغيل لإنشاء حساب مدير النظام، وتعطيل أي حساب افتراضي غير مُغيَّر

### 🤖 مساعد AI (محلي Ollama)
- أدوات محددة: ملخص المبيعات، بحث منتج، معلومات المتجر
- لا SQL مباشر، لا أوامر نظام، صلاحيات المستخدم مطبقة
- طلب غامض → يطلب توضيح، لا يخترع أرقاماً

### 🖨️ الطباعة والرمز التعريفي
- **إعدادات الطباعة في `/settings` فقط:** بطاقة «الطباعة» تعرض طابعات Windows المثبتة وخيار «طابعة النظام الافتراضية»، وبروتوكول `نص UTF-8` أو `TSPL / TSPL-EZ`، وعرض الورق وطول القص. تُحفظ في قاعدة المتجر وتُطبَّق فورًا؛ تبقى خانة «طباعة الإيصال مباشرة بعد كل بيع» في شاشة البيع كما هي.
- **الطباعة المباشرة (Windows فقط):** عند تفعيل خانة الطباعة التلقائية أو الضغط على «طباعة مباشرة» في سجل المبيعات/شاشة البيع، يُرسل الإيصال إلى الطابعة والبروتوكول المضبوطين عبر منفذ RAW، بلا مكتبات خارجية ولا خادم طباعة ولا سحابة. وضع `Utf8` يطبع النص فقط ولا ينتج رمزًا قابلًا للمسح؛ استخدم `TSPL` أو «معاينة المتصفح» عند الحاجة إلى الرمز.
- **قاعدة عمل ثابتة:** كل مستند مطبوع يحمل رمزًا تعريفيًا قابلًا للمسح يسمح باستدعاء العملية، ويُستخدم رمز QR لأنه يتسع لرمز الإيصال الطويل على الورق الحراري، مولَّدًا محليًا كـSVG (وبأمر `QRCODE` الأصلي في TSPL). عند مسح الرمز من شاشة البيع يُعرض الإيصال المرتبط مع خيار إعادة الطباعة بدل إضافة منتج إلى السلة. ويحمل الإيصال صراحةً عبارة «مستند غير قانوني — غير معتمد كفاتورة» إلى حين اكتمال المراجعة القانونية والضريبية (G-05 مفتوحة).
- **الطابعة الافتراضية التجريبية:** أُزيلت ملفات دعمها (المستمع على المنفذ 9100 وصفحته) نهائيًا؛ الطابعات المثبتة في Windows تبقى كما هي وتُستخدم عبر طابور الطباعة العادي.

**أين أجد المطبوعات؟**
- نسخة مؤرشفة لكل إيصال مطبوع مباشرةً: `%LOCALAPPDATA%\Wizz\PrintedReceipts\` أي `C:\Users\habit\AppData\Local\Wizz\PrintedReceipts\`، باسم `receipt-YYYYMMDD-HHmmss-<رقم البيع>.prn`. يمكن تغيير المجلد بالإعداد `ReceiptPrinter:ArchiveDirectory`.
- **التحقق المنفذ فعليًا (2026-12-23):** البناء صفر أخطاء و**744/744 اختبارًا ناجحًا** (40 نواة + 49 واجهة + 655 تكامل)، منها اختبارات توليد PDF عربي فعلي عبر Edge headless (`%PDF-`)، واختبارات تصدير البيانات ZIP/CSV بلا أسرار، واختبارات عبارة «مستند غير قانوني» في مخرجات الإيصال. جُرّب مسح رمز QR من صفحة معروضة بهاتف Farid. لم تُختبر الطباعة على طابعة حرارية حقيقية، وأسقط Farid هذا التحقق نهائيًا بقراره في 2026-12-23؛ تبقى نقاط توافق TSPL والعربية `NEEDS-VALIDATION` عند الرغبة في استخدام طابعة حقيقية (انظر D-39 في سجل القرارات).
- **التحقق المنفذ فعليًا (2026-12-24):** حزمة التثبيت v0.6.53 (`Wizz-Setup-0.6.53-win-x64.exe`) و**746/746 اختبارًا ناجحًا** (40 نواة + 51 واجهة + 655 تكامل). تشمل الحزمة نافذة تطبيق مستقلة خفيفة على الكمبيوتر عبر WebView2 Runtime الموجود في النظام (سقوط تلقائي إلى المتصفح إن غاب المحرك، وإغلاق النافذة يوقف الخادم)، وتشغيل الخادم مخفيًا عبر اختصارات PowerShell بلا Windows Script Host (VBS)، واختصار إيقاف، وتعطيل قائمة الزر الأيمن داخل التطبيق، وسطر حالة حيّ لقارئ الباركود، واستماعًا افتراضيًا على `127.0.0.1:52000` لجهاز جديد، ومساعدَي ربط ماسح الهاتف عبر USB والسماح للمنفذ 52000 في جدار الحماية. التحقق التفصيلي في `docs/TEST_RESULTS_LOG.md` (الأقسام 20 و21 و22).
- **تغييرات الواجهة والحد الأدنى (2026-12-24، الحزمة المصدرية v0.6.54 — مثبّت 0.6.54 لم يُبنَ بعد):** خُفِّض إطار Windows إلى 10 إصدار 1809 (بنية 17763) ويحتاج تحققًا فعليًا على جهاز 1809؛ وحُسِّن تباين الوضع الفاتح مع إبقاء ألوان الوضع الداكن كما هي، وأُضيفت لمسة عصرية تجريبية خفيفة للواجهة (تدرج خلفية، ظل للترويسة، زوايا أحدث) وخط عربي محلي `IBM Plex Sans Arabic` (رخصة SIL OFL 1.1) يعمل دون إنترنت. الاختبارات 746/746 ناجحة ولقطات قبل/بعد عبر Edge headless بلا أخطاء console؛ التفاصيل في `docs/TEST_RESULTS_LOG.md` (القسم 24).
- **نوبة تحسين الواجهة بعد 0.6.54 (2026-12-24، الحزمة المصدرية v0.6.55 — المثبّت بُني وسُجِّل محليًا: `publish/installer/Wizz-Setup-0.6.55-win-x64.exe`، 147.4 ميغابايت، غير موقّع):** استُبدل الخط بـ`Readex Pro` المحلي (رخصة SIL OFL 1.1)، وأُعيدت موازنة تباين الفاتح بلا مبالغة (نص ثانوي `#334155`، مساعد `#526176`، حدود `#cbd5e1`، حد حقول `#7b8ea6`)، وصُغِّرت الزوايا إلى 12/8px وخُفِّفت الظلال، وأُضيفت ألوان دلالية محدودة لبطاقات الإحصاء والإجراءات، وقُرِّب الداكن من Windows 11 (`#202020`/`#2b2b2b`)، وأُضيفت سمة ثالثة اختيارية «دافئ» (كريمي/بني) مع زرها في الإعدادات السريعة. الاختبارات 746/746 ناجحة ولقطات الفاتح/الدافئ/الداكن بلا أخطاء console؛ التفاصيل في `docs/TEST_RESULTS_LOG.md` (القسم 25).

---

## 🗺️ خارطة الطريق (Roadmap)

| المرحلة | الميزات | الحالة |
|---|---|---|
| **الأهداف القفزية (قريبة المدى)** | النظام الذي يسبقك إلى البيعة، المرافق الحارس، الذاكرة المؤسسية المحلية، الورقة تتكلم | ✅ معتمدة كخطة — الأولويات مُثبّتة (2026-11-23)؛ المرجع: `docs/proposals/LEAP_GOALS_NEAR_TERM_ROADMAP_PROPOSED_AR.md` |
| **MVP (P0)** | البيع، المنتجات، المتجر، المستخدمون، النسخ، AI، الإيصال | 🚧 **قيد التطوير** |
| **P1** | مخزون أساسي، عملاء/ديون، استيراد، طابعة/قارئ حقيقيين | 📋 مخطط |
| **V1.0** | تقارير متقدمة، تصدير Excel، إعدادات متقدمة | 📋 مخطط |
| **V1.5** | مزامنة متعددة الأجهزة، PostgreSQL، باقات/اشتراكات | 🔮 مستقبلي |
| **V2.0** | تطبيق هاتف، بوابة سحابية، تكاملات خارجية | 🔮 مستقبلي |

---

## 🤝 المساهمة

نرحب بمساهماتكم! راجعوا [دليل المساهمة](CONTRIBUTING.md) للبدء.

1. Fork المستودع
2. أنشئ فرع: `git checkout -b feature/amazing-feature`
3. التزم بالمعايير: `dotnet format`، اختبارات، تعليقات XML
4. Commit: `git commit -m 'feat: add amazing feature'`
5. Push وافتح Pull Request

---

## 📄 الترخيص

هذا المشروع مرخص تحت **رخصة MIT** — راجع [LICENSE](LICENSE) للتفاصيل.

---

## 🙏 شكر وتقدير

- **[.NET](https://dotnet.microsoft.com/)** — المنصة
- **[Blazor](https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor)** — واجهة الويب
- **[Entity Framework Core](https://efcore/)** — ORM
- **[Ollama](https://ollama.ai/)** — نماذج لغوية محلية
- **[OllamaSharp](https://github.com/ollama/ollamasharp)** — عميل .NET لـ Ollama
- **[xUnit](https://xunit.net/)** — إطار الاختبارات
- **[Contributor Covenant](https://www.contributor-covenant.org/)** — مدونة السلوك

---

## 📞 تواصل ودعم

| القناة | الوصف |
|---|---|
| [GitHub Issues](https://github.com/habita73/wizz/issues) | أخطاء، طلبات ميزات |
| [GitHub Discussions](https://github.com/habita73/wizz/discussions) | أسئلة، نقاشات، أفكار |
| [Security Policy](SECURITY.md) | الإبلاغ عن ثغرات أمنية |
| [Support](SUPPORT.md) | قنوات الدعم الكاملة |

---

<div align="center">

**صنع بـ ❤️ للتجار في الجزائر والعالم العربي**

*إذا أعجبك المشروع، لا تنسَ النجمة ⭐ — تدعم الاستمرارية!*

</div>
