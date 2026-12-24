# منظومة إدارة ومراقبة الأزمات والكوارث البيئية (ECDMS)

**الجهة المستفيدة:** بلدية طرابلس المركز — ليبيا
**الحالة:** المراحل السبعة مكتملة على بيئة التطوير (Linux) — **بانتظار التحقق البصري على Windows وإعلان V1** (انظر [docs/phase-7/README.md](docs/phase-7/README.md)).

تطبيق سطح مكتب (WPF) بمعمارية طبقية على .NET 10 وPostgreSQL: بلاغ ← حادث ←
تقييم مخاطر ← عمليات ميدانية (فرق/موارد/مهام/أضرار/خدمات) ← تنسيق مع الجهات ←
تقارير وتصدير — وكل انتقال يمرّ عبر صلاحيات وجدول قواعد نشط بقيد تدقيق.

## المتطلبات

- **Windows 10/11 مع .NET SDK 10** لتشغيل التطبيق نفسه (WPF — ADR-001).
  Visual Studio 2022+ أو SDK سطح المكتب كافيان.
- **.NET SDK 10** على أي منصة لبناء المكتبات وتشغيل الاختبارات (Linux/macosX مدعومان).
- **PostgreSQL 14+** (طُوّر واختُبر على 17).

## التثبيت والتشغيل (Windows)

1. **استنساخ المستودع** ثم استعادة الحزم:

   ```powershell
   dotnet restore ECDMS.sln
   ```

2. **إعداد قاعدة البيانات:** أنشئ قاعدة ومستخدماً:

   ```sql
   CREATE DATABASE ecdms;
   CREATE USER ecdms_app WITH PASSWORD 'اختر كلمة مرور قوية';
   GRANT ALL PRIVILEGES ON DATABASE ecdms TO ecdms_app;
   ```

3. **الإعدادات المحلية** (لا تُكتب قيم حقيقية داخل المستودع — D-05):
   انسخ `src/ECDMS.Desktop/appsettings.Local.example.json` إلى
   `src/ECDMS.Desktop/appsettings.Local.json` وضع وصلة الاتصال، وبيانات
   المدير التأسيسي المؤقتة إن أردت إنشاء أول حساب (تُحذف بعد أول تشغيل):

   ```json
   {
     "ConnectionStrings": {
       "Ecdms": "Host=localhost;Port=5432;Database=ecdms;Username=ecdms_app;Password=…"
     },
     "Bootstrap": {
       "AdminUsername": "admin",
       "AdminPassword": "كلمة-مؤقتة-قوية"
     }
   }
   ```

   الملف محجوب عن Git ولا يُرفق بأي نشر.

4. **ترحيل المخطط** (يُبنى 32 جدولاً):

   ```powershell
   dotnet tool restore
   $env:ECDMS_DESIGN_CS = "Host=localhost;Port=5432;Database=ecdms;Username=ecdms_app;Password=…"
   dotnet ef database update --project src/ECDMS.Infrastructure --context EcdmsDbContext
   ```

   (البذر الأولي — 55 صلاحية، 10 أدوار، مصفوفة 282 منحاً، أنواع الأزمات، قواعد
   انتقال، معايير مخاطر، خدمات بلدية، دليل جهات، إعدادات تشغيل — يجري تلقائياً
   عند أول تشغيل للتطبيق، إضافة الناقص فقط.)

5. **تشغيل التطبيق:**

   ```powershell
   dotnet run --project src/ECDMS.Desktop
   ```

   سجّل الدخول باسم مديرك التأسيسي وغيّر كلمة المرور فوراً، ثم احذف حقل
   `Bootstrap` من الإعدادات المحلية.

## إعداد API

لا تُحفظ مفاتيح API أو سلاسل اتصال قاعدة البيانات في ملفات المستودع. قبل تشغيل
واجهة API، اضبط المتغيرات التالية في بيئة التشغيل:

```powershell
$env:ConnectionStrings__Ecdms = "Host=localhost;Port=5432;Database=ecdms;Username=ecdms_app;Password=…"
$env:Api__ApiKey = "ضع-مفتاحاً-عشوائياً-قوياً"
$env:Api__IntegrationActorId = "GUID-لحساب-خدمة-داخلي"
$env:Api__PublicIntakeActorId = "GUID-لحساب-استقبال-البلاغات"
dotnet run --project src/ECDMS.Api
```

يتوقف التطبيق برسالة واضحة إذا لم تُضبط المتغيرات المطلوبة. يجب أن يكون الحسابان
نشطين وغير تجريبيين؛ امنح حساب استقبال البلاغات صلاحية `report.create` فقط.
تُخدم البوابة من الـAPI على النطاق نفسه، وتسمح فقط بقراءة أنواع الحوادث وإرسال
بلاغ جديد بمعدل أقصاه خمسة طلبات في الدقيقة لكل عنوان IP. لا تعرض البوابة سجل
البلاغات ولا تحمل مفتاح API في المتصفح.

عند استخدام ميزة البيانات التجريبية، عيّن `ECDMS_DEMO_PASSWORD` إلى كلمة مرور
قوية لحساب `demo_user` قبل تنفيذ البذر؛ لا توجد كلمة مرور تجريبية ثابتة في المصدر.

## التشغيل بـDocker (قاعدة البيانات)

أسرع طريق للتجربة: قاعدة PostgreSQL داخل حاوية والتطبيق المكتبي يجري على Windows
كما هو (WPF لا يعمل في حاوية Linux — ADR-001):

```powershell
copy .env.example .env        # ثم عدّل POSTGRES_PASSWORD في .env
docker compose up -d db
# وصلة الاتصال في appsettings.Local.json:
#   Host=localhost;Port=5432;Database=ecdms;Username=ecdms;Password=نفس-.env
 dotnet run --project src/ECDMS.Desktop
```

وتشغيل كامل حزم الاختبارات داخل الحاوية (Linux — بلا تثبيت SDK محلي):

```powershell
docker compose --profile test run --rm tests
```

الملفات: `docker-compose.yml` (قاعدة 17 + حاوية اختبار اختيارية بصحة `pg_isready`)
و`Dockerfile.test` (SDK 10 — يستعيد ويبني ويشغّل الوحدة+المعمارية+التكامل) و`.env.example`
(لا سرّات في المستودع — `.env` محجوب عن Git). البيانات في volume `ecdms-pgdata`
تنجو إعادة التشغيل؛ `docker compose down -v` يحذفها صراحةً.

## الاختبارات

```powershell
# الوحدة + المعمارية + التكامل (بلا قاعدة — التكامل يتخطّى بسبب معلن):
dotnet test ECDMS.sln --configuration Release

# التكامل على قاعدة حقيقية (اسم القاعدة يجب أن يحمل «test» حمايةً للبيانات):
$env:ECDMS_TEST_CS = "Host=localhost;Port=5432;Database=ecdms_test;Username=ecdms_app;Password=…"
dotnet test tests/ECDMS.IntegrationTests --configuration Release
```

الحزمة الكاملة الحالية: **179 اختباراً** (79 وحدة + 13 معمارية + 87 تكامل).

## بناء التوزيع

```powershell
dotnet build ECDMS.sln --configuration Release
```

مخرجات التطبيق في `src/ECDMS.Desktop/bin/Release/net10.0-windows/`.

## هيكل المستودع

| المسار | المحتوى |
|--------|---------|
| `docs/phase-0/` | التحليل والتصميم المعتمد (نطاق/معمارية/قاعدة/RBAC/سيناريوهات قبول/قرارات) |
| `docs/phase-1/` … `docs/phase-7/` | سجلات إنجاز المراحل Seven بالتحقق والقيود |
| `src/ECDMS.Domain` | قواعد Domain ثابتة (انتقالات، استثناءات) |
| `src/ECDMS.Application` | عقود الخدمات والشاشات والتنقل |
| `src/ECDMS.Infrastructure` | التنفيذ: EF Core + PostgreSQL، خدمات، بذر، ترحيلات |
| `src/ECDMS.Desktop` | WPF: Shell + 18 شاشة خلف صلاحياتها |
| `tests/` | وحدة + معمارية + تكامل على PostgreSQL حقيقي |
| `tools/map` | أداة بناء طبقة الخريطة المحلية MBTiles من OSM |

## القيود المعروفة

- **Windows مطلوب لتشغيل الواجهة** (ADR-001): بناء Linux يتحقق من الترجمة
  والمنطق لا من العرض البصري — قائمة التحقق البصري المطلوبة في
  [docs/phase-7/README.md](docs/phase-7/README.md).
- **لا إرسال خارجي في V1** (D-09): الإشعارات داخل التطبيق فقط، والبريد
  بوابة معطّلة صراحة.
- **V1 لم يُعلَن**: سيناريو E2E التفاعلي الـ16 خطوة على Windows شرطه الأخير.
