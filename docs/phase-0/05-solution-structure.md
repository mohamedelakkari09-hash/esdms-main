# 05 — هيكل Solution والمشاريع

## أ. الشجرة

```
ECDMS.sln
├── Directory.Build.props            # TargetFramework مشترك + TreatWarningsAsErrors + LangVersion
├── Directory.Packages.props         # Central Package Management (إصدارات موحدة)
├── .editorconfig                    # أسلوب الأكواد + ترميز UTF-8
├── src/
│   ├── ECDMS.Domain/                # net10.0 — بلا اعتماديات خارجية
│   │   ├── Entities/                # Incident, IncidentReport, TaskItem, Team, Resource, ...
│   │   ├── Enums/                   # IncidentStatus, SeverityLevel, TaskStatus, ...
│   │   ├── Rules/                   # StatusTransitionRules, ClosureRequirements
│   │   ├── ValueObjects/            # Coordinates, DateRange, AuditStamp
│   │   └── Events/                  # (V1) تعريفات أحداث داخلية بسيطة
│   ├── ECDMS.Contracts/             # net10.0 — عقود التكامل والأنواع المشتركة
│   │   ├── Common/                  # PagedResult, Result, ErrorCodes
│   │   └── Integration/             # IExternalAgencyContract, NotificationContracts
│   ├── ECDMS.Application/           # net10.0
│   │   ├── Abstractions/            # IAppDbContext, ICurrentuser, IClock, IAttachmentStore, IAuditService
│   │   ├── Services/                # ReportService, IncidentService, RiskService, TaskService, ...
│   │   ├── Queries/                 # لوحة القيادة، القوائم، البحث (قراءة)
│   │   ├── Commands/                # عمليات الكتابة
│   │   ├── Validation/              # FluentValidation
│   │   ├── Security/                # IPermissionService + سياسات
│   │   └── Exceptions/              # استثناءات تطبيقية معرّفة (DomainException, ForbiddenException...)
│   ├── ECDMS.Infrastructure/        # net10.0
│   │   ├── Data/                    # EcdmsDbContext, Configurations/, Migrations/
│   │   ├── Repositories/
│   │   ├── Identity/                # PasswordHasher, SessionService, PermissionResolver
│   │   ├── Auditing/                # AuditWriter
│   │   ├── Attachments/             # FileSystemAttachmentStore + validators
│   │   ├── Notifications/           # InAppNotifier + Outbox
│   │   └── Resilience/              # ConnectionHealth, معالجة فشل الاتصال
│   ├── ECDMS.Reporting/             # net10.0
│   │   ├── Models/                  # ReportRequest/DataSet (لا EF)
│   │   ├── Pdf/                     # QuestPDF قوالب
│   │   └── Excel/                   # ClosedXML قوالب
│   ├── ECDMS.Integrations/          # net10.0 — بوابات خارجية خلف واجهات
│   │   └── (V1) EmailGateway DisabledGateway
│   └── ECDMS.Desktop/               # net10.0-windows + UseWPF + EnableWindowsTargeting
│       ├── App.xaml / App.xaml.cs   # Composition Root + Host
│       ├── Shell/                   # MainWindow, Sidebar, TopBar, NavigationService
│       ├── Views/                   # 18 شاشة (XAML فقط للعرض)
│       ├── ViewModels/              # Shell + لكل شاشة ViewModel
│       ├── Controls/                # مكونات مُعاد استخدامها (KpiTile, StatusBadge, EmptyState)
│       ├── Resources/               # Styles/, Colors/, Fonts/, Icons/, Templates/
│       ├── Dialogs/                 # نوافذ التفاصيل والتأكيد
│       └── Converters/
├── tests/
│   ├── ECDMS.UnitTests/             # net10.0 — قواعد Domain + Application Services (mocked)
│   ├── ECDMS.IntegrationTests/      # net10.0 — EF + PostgreSQL حقيقي + سيناريوهات E2E للخدمات
│   └── ECDMS.ArchitectureTests/     # net10.0 — قواعد الاعتمادية والفصل
├── docs/
│   ├── phase-0/                     # هذه الحزمة
│   ├── adr/                         # ADRs لاحقة
│   ├── operations/                  # دليل التشغيل، النسخ الاحتياطي، استعادة
│   └── user/                        # دليل المستخدم
├── scripts/
│   ├── db-init.sql                  # إنشاء قاعدة/مستخدم خدمة (بلا كلمات مرور ثابتة)
│   ├── seed-demo.sql | seed-demo/   # بيانات تجريبية موسومة IsDemo
│   └── backup.sh | restore.sh       # نسخ احتياطي/استعادة مع فحص
└── README.md                        # بناء وتشغيل من الصفر
```

## ب. جدول الاعتمادية (يُفحص آليًا في ArchitectureTests)

| المشروع | يعتمد على |
|----------|-----------|
| ECDMS.Domain | — |
| ECDMS.Contracts | Domain |
| ECDMS.Application | Domain, Contracts |
| ECDMS.Infrastructure | Domain, Application, Contracts |
| ECDMS.Reporting | Domain, Contracts |
| ECDMS.Integrations | Contracts |
| ECDMS.Desktop | كل المشاريع (Composition Root) |
| الاختبارات | المشاريع المختبرة |

**محظورات معمارية (اختبارات فاشلة عند الخرق):**
1. Domain لا يستورد `System.Data`, `Microsoft.EntityFrameworkCore`, أو أي WPF.
2. Application لا يستورد `Microsoft.EntityFrameworkCore` ولا `System.Windows.*`.
3. لا `using System.Windows` في أي ViewModel.
4. لا `Console.WriteLine` في المشاريع الإنتاجية (التسجيل عبر ILogger).
5. ViewModels لا تحتوي SQL أو EF أو منطق قواعد أعمال (يُفحص بعدد استدعاءات الخدمات فقط — يدوي + تنضيد).

## ج. إعدادات البناء

```xml
<!-- Directory.Build.props -->
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <LangVersion>14.0</LangVersion>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  <AnalysisLevel>latest-recommended</AnalysisLevel>
  <InvariantGlobalization>false</InvariantGlobalization> <!-- دعم التقويم/الأرقام العربية -->
</PropertyGroup>
```

- `ECDMS.Desktop.csproj` يستبدل بـ: `<TargetFramework>net10.0-windows</TargetFramework>`, `<UseWPF>true</UseWPF>`, `<EnableWindowsTargeting>true</EnableWindowsTargeting>` (لبناء المشروع على بيئة غير Windows للتحقق من الترجمة فقط).
- **Central Package Management** عبر `Directory.Packages.props` لتوحيد الإصدارات.
- بيئة Windows المطلوبة للتشغيل النهائي: .NET 10 SDK + VS 2022 17.12+ أو `dotnet` CLI.

## د. قواعد التسمية

| العنصر | القاعدة | مثال |
|--------|---------|------|
| ملفات | PascalCase | `IncidentService.cs` |
| View/ViewModel | ازدواج متطابق | `IncidentsView.xaml` ↔ `IncidentsViewModel.cs` |
| DTOs | صفة + الاسم | `IncidentSummaryDto`, `CreateReportCommand` |
| واجهات | بادئة I | `IIncidentRepository` |
| جداول قاعدة | جمع English snake | `incident_status_history` |
| أعمدة | snake_case | `created_at`, `incident_id` |
| حالات (enum) | اسم واضح ثابت | `FieldMonitoring` |
| صلاحيات | `module.action` | `incident.change_severity` |
| اختبارات | `Method_Scenario_Expected` | `Allocate_UnavailableResource_Throws` |

## هـ. خطة التشغيل المحلية (تُكتب في README المرحلة 1)

```bash
# 1) المتطلبات: .NET 10 SDK + PostgreSQL 16/17
# 2) إنشاء قاعدة البيانات
psql -f scripts/db-init.sql
# 3) ترحيل المخطط
dotnet ef database update -p src/ECDMS.Infrastructure -s src/ECDMS.Desktop
# 4) بيانات تجريبية (اختياري)
psql -f scripts/seed-demo.sql
# 5) البناء والاختبار
dotnet build ECDMS.sln
dotnet test
# 6) التشغيل (Windows)
dotnet run --project src/ECDMS.Desktop
```

إعدادات الاتصال: `appsettings.json` عام + `appsettings.Local.json` (خارج Git) أو متغيرات بيئة —
لا كلمات مرور في المستودع أبدًا.
