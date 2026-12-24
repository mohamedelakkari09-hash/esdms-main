# 03 — المعمارية المقترحة ومبرراتها

## أ. النمط العام

**MVVM + معمارية طبقات (Layered Clean-ish)** مع فصل صريح:

```mermaid
flowchart TB
    subgraph Desktop ["ECDMS.Desktop — WPF (net10.0-windows)"]
        V[Views + Styles] --- VM[ViewModels]
        NAV[Navigation / Dialogs / Shell]
    end
    subgraph AppLayer ["ECDMS.Application — حالات الاستخدام"]
        USECASES[Application Services / Use Cases]
        VAL[Validation]
        DTO[DTOs + Mapping]
    end
    subgraph Core ["ECDMS.Domain — نواة الأعمال"]
        ENT[Entities + Value Objects]
        RULES[Domain Rules + State Machine]
        ENUMS[Enums + Guards]
    end
    subgraph Infra ["ECDMS.Infrastructure — التقنيات"]
        EF[(EF Core + Npgsql → PostgreSQL)]
        AUD[Audit / Attachments / File Store]
        LOG[Logging / Notifications Outbox]
    end
    REP["ECDMS.Reporting — PDF/Excel"] --> DTO
    INT["ECDMS.Integrations — بوابات خارجية"] --> CTR["ECDMS.Contracts — عقود API"]
    CTR --> APP2[ECDMS.Contracts فقط]

    V --> VM
    VM --> USECASES
    USECASES --> RULES
    USECASES --> EF
    USECASES --> REP
    USECASES --> INT
    LOG -.-> EF
```

**قاعدة الاعتمادية (يفرضها اختبار معماري):**

```
Domain         ← لا يعتمد على أي مشروع آخر
Contracts      ← يعتمد على Domain (أنواع مشتركة فقط)
Application    ← يعتمد على Domain + Contracts
Infrastructure ← يعتمد على Domain + Application (تنفيذ واجهات Application) + Contracts
Reporting      ← يعتمد على Domain + Contracts
Integrations   ← يعتمد على Contracts (+ Domain للأنواع)
Desktop        ← يعتمد على كل شيء (نقطة التركيب الوحيدة)
Tests          ← يعتمد على ما تختبره
```

- **لا** يُسمح بوضع منطق أعمال في Code-behind أو ViewModel. ViewModel يستدعي خدمة فقط.
- **لا** يلمع Infrastructure أنواع EF داخل Application: Application يعرّف واجهات (مثل `IIncidentRepository`, `IAppDbContext`, `IAuditWriter`) وInfrastructure ينفذها.
- **DI**: Application يسجّل خدماته، Infrastructure يسجّل تنفيذاتها، Desktop يجمّع في Composition Root واحد.

## ب. لماذا هذه المعمارية (المبررات)

| القرار | المبرر | البديل المرفوض |
|--------|--------|----------------|
| طبقات منفصلة بدل مشروعين | فصل اختبارات قواعد الأعمال عن WPF؛ يسمح ببناء Domain/Application على Linux | N-Tier مدمج: يمنع اختبارًا سريعًا ويفرض تحميل WPF في الاختبارات |
| MVVM صارم بلا Code-behind منطق | قاعدة المستخدم الإلزامية + قابلية اختبار | كود مختلط: يصعب الاختبار ويصعّب تغيير المظهر |
| Repository محدود (لا Enterprise Repository لكل جدول) | تبسيط V1 مع إبقاء الواجهة قابلة للاختبار | EF DbContext مباشر في ViewModels: يربط الواجهة بقاعدة البيانات |
| بدون MediatR/CQRS كامل في V1 | 70% من العمليات CRUD + قواعد انتقال؛ MediatR يضيف تعقيدًا لا يقابله وفور في V1 | Orchestration layer ثقيل مبكرًا — قابل للإضافة لاحقًا |
| Domain State Machine داخل Domain | قواعد انتقال الحالة منطق أعمال نقي قابل لاختبار بلا قاعدة بيانات | قواعد الانتقال مبعثرة في الواجهة/الاستعلامات |
| معالجة أخطاء مركزية | عرض رسالة عربية مفهومة + تسجيل تقني منفصل عن المستخدم | try/catch موزع برسائل تقنية |

## ج. التقنيات المعتمدة والمكتبات الخارجية

| الحاجة | المكتبة | الإصدار | الرخصة | سبب الحاجة/التوافق |
|--------|---------|---------|--------|---------------------|
| بناء وتشغيل | .NET SDK | 10 LTS | — | مدعوم حتى 14/11/2028 |
| MVVM | CommunityToolkit.Mvvm | 8.x+ | MIT | Source generators تُقلل الكود اليدوي؛ لا علاقة بـWPF فيتم اختباره في أي بيئة |
| DI/Logging | Microsoft.Extensions.* | 10.x | MIT | معيار .NET، متوافق مباشرة |
| تسجيل ملفات | Serilog + sinks | 4.x | Apache-2.0 | تدوير ملفات ومستويات؛ بديل: Microsoft.Logging فقط |
| الوصول للبيانات | EF Core + Npgsql | 10.x | Apache-2.0 | الدعم الرسمي لـPostgreSQL على .NET 10 |
| التحقق | FluentValidation | 11.x | Apache-2.0 | قواعد تحقق خارج الـDTO وفي طبقة التطبيق |
| الخرائط | Mapsui.Wpf | 5.x | MIT | WPF + خرائط MBTiles غير متصلة |
| PDF | QuestPDF | حالي | Community (مجاني <1M$) | يوثّق أن البلدية تحقق شرط الرخصة؛ بديل MIT: PdfSharpCore |
| Excel | ClosedXML | 0.104+ | MIT | تصدير xlsx بلا Excel مثبت |
| اختبارات | xUnit + NSubstitute + FluentAssertions | حالي | MIT/MIT/Apache | معيار .NET |
| اختبار تكامل | Testcontainers.PostgreSql إن توفّر Docker، وإلا PostgreSQL محلي | — | MIT | حاوية معزولة للاختبار |
| فحص المعمارية | NetArchTest.Vsix أو فحص xUnit مخصص بالـreflection | — | Apache/MIT | تطبيق قاعدة الاعتمادية آليًا |

**قاعدة:** كل مكتبة خارجية تُضاف مع توثيق (السبب + الرخصة + التوافق مع net10.0) في ADR، كما يوجب بند 18.

## د. قوائق تقنية ملزمة

1. **async/await** في كل I/O (قاعدة بيانات، ملفات، شبكة)؛ لا `async void` إلا لأحداث WPF.
2. **معاملات (Transactions)** في Application عند تعدد الكتابات المترابطة (مثل: إنشاء حادث + تحديث البلاغ + سجل التدقيق = معامل واحد).
3. **إلغاء (CancellationToken)** يمرّ عبر كل المسار حتى لا تتجمد الواجهة.
4. **الأخطاء:** طبقة الاستخدام تلتقط وتترجم إلى نتيجة مفهومة (`Result`/استثناءات تطبيقية معرّفة)؛ التفاصيل التقنية تُسجّل في السجل، لا تُعرض للمستخدم.
5. **الصلاحيات** تُفحص في Application Services قبل التنفيذ (Enforcement Point مركزي)، لا في View.
6. **سجل التدقيق** يُكتب داخل نفس المعاملة للمعاملات الحساسة.
7. **المرفقات** تُخزن خارج قاعدة البيانات في مجلد بيانات محلي بمسارات مولّدة (لا أسماء أصلية)، مع فحص نوع/حجم/محتوى.

## هـ. الرسم المعماري للنشر (V1)

```mermaid
flowchart LR
    PC1["حاسبة موظف<br/>ECDMS.exe (WPF)"] ---|TCP 5432 / TLS إن أمكن| PG[("PostgreSQL<br/>خادم البلدية على LAN")]
    PC1 --- FS[("مجلد المرفقات<br/>مشاركة محليّة أو قرص الخادم")]
    PC1 --- MAPS[("ملفات خرائط MBTiles<br/>محليّة")]
    BACKUP["نسخ احتياطي<br/>pg_dump مجدول + فحص استعادة"] -.-> PG
```

- **متطلبات التشغيل:** Windows 10/11 أو Windows Server، .NET 10 Desktop Runtime، إمكانية الوصول لخادم PostgreSQL على الشبكة المحلية.
- **انقطاع الشبكة:** فشل الاتصال = رسالة عربية واضحة + الاحتفاظ بما هو مفتوح + حفظ مسودات البلاغ محليًا مؤقتًا (إن اعتُمد D-02) — لا مزامنة تلقائية.
