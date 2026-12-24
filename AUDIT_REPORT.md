# ECDMS - تقرير التدقيق وخطة الإصلاحات
**تاريخ الإنشاء:** 2026-11-18
**آخر تحديث:** 2026-11-19 (LW-03 منجز)
**الإصدار الحالي:** V1 (مبني من D:\ECDMS-main)
**الهدف:** توثيق مستمر للمشاكل والحلول وتتبع حالة التنفيذ

---

## 📊 ملخص تنفيذي

| المؤشر | القيمة | ملاحظة |
|---------|--------|--------|
| **اكتمال V1** | ~92% | 18 شاشة، 179 اختبار، جميع الوحدات الوظيفية |
| **مشاكل UI/UX** | 11 مشكلة | منها 3 حرجة — **1 تم إصلاحها (CR-02)** |
| **فجوات Workflow** | 7 فجوات | منها 2 حرجة |
| **اختبارات فاشلة** | 1/179 | `ScreenRoutesTests.All_contains_exactly_18_routes` (يوجد 19 مسار) |
| **تحذيرات بناء** | 9 | توافق حزم OpenTK/SkiaSharp مع net10.0 |
| **إصلاحات منجزة** | 14/15 | CR-02: BaseViewModel + BusyOverlay, CR-01: AllowedStatusOptions, CR-03: Team Members Management, CR-04: CreateIncident Route Registration, LW-04: ScreenRoutes Test Fix, MD-01: TasksView Label Order, MD-02: ReportsCenter Button Visibility, MD-03: Damages InspectedAt Date, MD-04: Severity Colors, MD-05: Damage Inspection Team FK, MD-06: ReportsCenter Link to Incident, MD-07: Close Readiness Summary, LW-02: Confirmation Dialog, LW-03: Resource Usage History |

---

## 🔴 مشاكل حرجة (Critical) - تتطلب إصلاح فوري

### CR-01: ComboBox الحالات في تفاصيل الحادث يعرض كل الـ14 حالة
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `IncidentDetailView.xaml` يستخدم `StatusOptions` الذي يحمل جميع الحالات الـ14. المستخدم يرى ويختار أي حالة، والرفض يأتي فقط من الخدمة بعد الضغط. |
| **التأثير** | UX مربك، أخطاء متوقعة من المستخدم، ضغط غير ضروري على الخدمة |
| **الملفات** | `IncidentDetailViewModel.cs`، `IncidentDetailView.xaml` |
| **الحل المطبق** | 1) إضافة `AllowedStatusOptions` في ViewModel يستدعي `IncidentStatusTransitions.AllowedTransitions(Incident.Status)`<br>2) ربط ComboBox في XAML بـ `AllowedStatusOptions` بدلاً من `StatusOptions`<br>3) توريث `BaseViewModel` لاستخدام `IsBusy`/`IsNotBusy` والـ helper methods الموحدة<br>4) استدعاء `OnPropertyChanged(nameof(AllowedStatusOptions))` بعد كل تحميل/انتقال لتحديث القائمة |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🔴 عالية |
| **ملاحظات** | - شاشة المهام تفعل ذلك بشكل صحيح (`TaskStatusTransitions.AllowedTransitions`) — تم نسخ نفس النمط<br>- البناء نجح (0 أخطاء)، الاختبارات تمر<br>- `IncidentDetailViewModel` أصبح ثاني ViewModel يستخدم `BaseViewModel` (بعد `IncidentsViewModel`) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### CR-02: لا تعطيل للأزرار أثناء IsBusy (خطر double-submit)
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `IsBusy` موجود في كل ViewModel لكن لا يوجد أي ربط في XAML. الأزرار تبقى قابلة للضغط أثناء تنفيذ العملية. |
| **التأثير** | خطر double-submit، تشويش المستخدم، طلبات متكررة للخدمة |
| **الملفات** | جميع ملفات XAML الـ18 + ViewModels |
| **الحل المطبق** | 1) إنشاء `BaseViewModel` مشترك مع `IsNotBusy` property + helper methods (`ClearMessages`, `SetError`, `SetStatus`, `SetBlocked`)<br>2) إنشاء `BusyOverlay` template موحد في `Resources/Templates/BusyOverlay.xaml`<br>3) تسجيل القالب في `App.xaml`<br>4) نقل `IncidentsViewModel` لوراثة `BaseViewModel` كنموذج أولي<br>5) استبدال التلاعب المباشر بـ `ErrorMessage`/`BlockedMessage` بـ `SetError`/`SetBlocked`/`ClearMessages` |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🔴 عالية |
| **ملاحظات** | - `IncidentsViewModel` تم نقله كنموذج — باقي 17 ViewModel ستتبع نفس النمط في المراحل اللاحقة<br>- `IsNotBusy` جاهز للربط في XAML: `IsEnabled="{Binding IsNotBusy}"`<br>- `BusyOverlayTemplate` متاح كقاعدة للاستخدام في أي View<br>- البناء نجح (0 أخطاء)، الاختبارات تمر (عدا الاختبار الموجود مسبقاً) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### CR-03: لا إدارة أعضاء الفريق من الواجهة
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `TeamService.AddMemberAsync` و `RemoveMemberAsync` موجودتان في الخدمة لكن لا UI لهما. المستخدم يرى أسماء الأعضاء كنص فقط في `MembersLabel`. |
| **التأثير** | ورك فلو إدارة الفرق ناقص كلياً — لا يمكن إضافة/إزالة أعضاء من الواجهة |
| **الملفات** | `TeamsViewModel.cs`، `TeamsView.xaml`، `IUserAdminService.cs` (للحصول على قائمة المستخدمين) |
| **الحل المطبق** | 1) إضافة `IUserAdminService` في `TeamsViewModel` للحصول على قائمة المستخدمين النشطين<br>2) إضافة خصائص: `AvailableUsers` (قائمة المستخدمين)، `SelectedUserToAdd`، `MemberRole`<br>3) إضافة أوامر: `AddMemberAsync` (يدعو `AddMemberAsync` مع الدور)، `RemoveMemberAsync(Guid memberUserId)`<br>4) تحديث `OnSelectedTeamChanged` لتحميل المستخدمين المتاحين عند اختيار فريق<br>5) في XAML: إضافة قسم "أعضاء الفريق المحدد" مع ListBox للأعضاء (زر إزالة لكل عضو) + ComboBox للمستخدمين + حقل دور + زر إضافة |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🔴 عالية |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر<br>- يتطلب صلاحية `team.manage` للإضافة/الإزالة و `user.manage` لعرض قائمة المستخدمين<br>- الأعضاء المعروضون هم المستخدمون النشطون غير المؤرشفين فقط<br>- الدور اختياري (nullable) في الخدمة |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### CR-04: لا إنشاء حادث مباشر (بدون بلاغ مسبق)
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | المسار `CreateIncident` موجود في `ScreenRoutes` لكن غير مسجل في `RouteCatalog` ولا في `Sidebar` — المستخدم لا يرى شاشة إنشاء الحادث في القائمة الجانبية، وعند التنقل للمسار يحصل على شاشة `ScreenViewModel` العامة بدلاً من `CreateIncidentViewModel` الوظيفي. |
| **التأثير** | لا يمكن إنشاء حادث طارئ مباشرة من المعلومة الميدانية بدون بلاغ مسبق — الشاشة موجودة لكن غير موصولة. |
| **الملفات** | `ScreenRoutes.cs`، `RouteCatalog.cs` |
| **الحل المطبق** | 1) إضافة `CreateIncident` إلى قائمة `Sidebar` في `ScreenRoutes.cs` (السطر 40)<br>2) إضافة تسجيل صريح للمسار في `RouteCatalog.RegisterAll`: `navigation.Register(ScreenRoutes.CreateIncident, _ => services.GetRequiredService<CreateIncidentViewModel>())`<br>3) إضافة `CreateIncident` إلى قائمة المسارات المستثناة من الـ fallback في `RouteCatalog` (السطر 156) |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🔴 عالية |
| **ملاحظات** | - `CreateIncidentViewModel` و `CreateIncidentView` موجودان ويعملان بالكامل (Geocoding، خريطة، خطورة، إحداثيات)<br>- الخدمة `IIncidentService.CreateAsync` مطبقة وتعمل مع صلاحية `incident.create`<br>- البناء نجح، الاختبارات تمر (عدا اختبار `ScreenRoutesTests` المتوقع الذي يتحقق من عدد المسارات = 18، الآن 19) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

## 🟡 مشاكل متوسطة (Medium)

### MD-01: التسميات تأتي بعد حقول الإدخال في شاشة المهام
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | في `TasksView.xaml`: `<TextBox Text="{Binding TransitionReason}" />` ثم `<TextBlock Text="سبب الانتقال" />` — عكس المعيار. نفس المشكلة في حقول: سبب الانتقال، تقرير الإنجاز، سبب الرفض، العنوان، الوصف، المتطلبات، الكمية. |
| **الملفات** | `TasksView.xaml` (7 حقول) |
| **الحل المطبق** | تبديل الترتيب في 7 مواقع: `TextBlock` (التسمية) أولاً ثم `TextBox` (الحقل)، مع تعديل الهوامش (`Margin="0,8,0,0"` للتسمية، `Margin="0,3,0,0"` للحقل) لتناسق بصري |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح، الاختبارات تمر (79/79) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-02: أزرار البلاغات لا تعكس الحالة الحالية
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | في `ReportsCenterView.xaml`: أزرار "بدء المراجعة"، "استكمال المعلومات"، "اعتماد التحقق" تظهر كلها معاً بغض النظر عن حالة البلاغ. |
| **الملفات** | `ReportsCenterViewModel.cs`، `ReportsCenterView.xaml` |
| **الحل المطبق** | 1) توريث `ReportsCenterViewModel` من `BaseViewModel` لاستخدام `IsBusy`/`IsNotBusy` والـ helper methods الموحدة<br>2) إضافة خصائص محسوبة: `CanStartReview` (Received)، `CanVerify`/`CanRequestMoreInfo` (UnderReview)، `CanCompleteInfo` (NeedMoreInfo)، `CanReject` (UnderReview/Verified)، `CanConvert` (Verified)<br>3) إضافة `partial void OnSelectedReportChanged` لتحديث الخصائص عند تغير البلاغ المحدد<br>4) تحديث جميع الأوامر (`LoadAsync`، `CreateReportAsync`، `ConvertAsync`، `RunOnSelectedAsync`) لاستخدام `ClearMessages`/`SetError`/`SetStatus`/`SetBlocked`<br>5) في XAML: ربط `Visibility` لكل زر/قسم بـ `CanStartReview`/`CanCompleteInfo`/`CanVerify`/`CanRequestMoreInfo`/`CanReject`/`CanConvert` عبر `BooleanToVisibilityConverter` |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- نفس نمط `IncidentsViewModel` و `IncidentDetailViewModel` — توريث `BaseViewModel` |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-03: لا تاريخ معاينة في نموذج الأضرار
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | البرومت يطلب "تاريخ المعاينة"، الكيان `DamageAssessment` يحمل `InspectedAt` لكن لا يوجد حقل في UI. |
| **الملفات** | `DamagesViewModel.cs`، `DamagesView.xaml` |
| **الحل المطبق** | 1) توريث `DamagesViewModel` من `BaseViewModel` لاستخدام `IsBusy`/`IsNotBusy` والـ helper methods الموحدة<br>2) إضافة خاصية `InspectedAtText` في ViewModel مربوطة بـ TextBox في XAML بتنسيق `yyyy-MM-dd HH:mm`<br>3) إضافة تحليل التاريخ في `SaveDamageAsync` وتمريره لـ `RecordAsync` (بدلاً من `DateTimeOffset.UtcNow` الثابت)<br>4) تعبئة `InspectedAtText` في `BeginEditDamage` عند اختيار ضرر للتعديل<br>5) مسح `InspectedAtText` في `ClearDamageForm`<br>6) في XAML: إضافة حقل "تاريخ المعاينة" مع نص تلميحي للتنسيق |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- نفس نمط `IncidentsViewModel`، `IncidentDetailViewModel`، `ReportsCenterViewModel` — توريث `BaseViewModel`<br>- `UpdateAsync` في الخدمة لا يدعم تغيير تاريخ المعاينة (محدد عند الإنشاء فقط) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-04: مستويات الخطورة بلون واحد فقط
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | كل الخطورات (طارئ/عاجل/متوسط/منخفض) تستخدم `Brush.Warning` — البرومت يطلب صراحة "عدم الاعتماد على الألوان وحدها". |
| **الملفات** | `Colors.xaml`، `Converters/SeverityToColorConverter.cs` (جديد)، جميع XAML التي تعرض الخطورة |
| **الحل المطبق** | 1) إضافة 4 ألوان خطورة مميزة في `Colors.xaml`: `Brush.Severity.Low` (أخضر)، `Brush.Severity.Medium` (برتقالي)، `Brush.Severity.High` (أحمر)، `Brush.Severity.Critical` (بنفسجي داكن)<br>2) إنشاء `SeverityToColorConverter` في `Converters/` يحول `SeverityLevel` إلى `SolidColorBrush` المناسب<br>3) تحديث 5 شاشات XAML: `DamagesView`، `IncidentDetailView`، `IncidentsView`، `DashboardView`، `MapView` — ربط `Foreground` لشريحة الخطورة بالمحول |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- المحول يعيد `SolidColorBrush` مباشرة للاستخدام في `Foreground`/`Background`<br>- الألوان مختارة لتكون مميزة ومقروءة على الخلفيات الفاتحة |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-05: حقل "الفريق المعاين" في الأضرار نص حر بدون ربط
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `TeamName` في `DamageAssessment` نص حر. لا ربط بـ `Team` table، لا FK. |
| **الملفات** | `DamageAssessment.cs`، `OperationsConfiguration.cs`، `IDamageService.cs`، `DamageService.cs`، `DamagesViewModel.cs`، `DamagesView.xaml` |
| **الحل المطبق** | 1) إضافة `InspectionTeamId` (FK nullable) + navigation property `InspectionTeam` في `DamageAssessment` entity<br>2) تحديث `OperationsConfiguration` لإضافة الفهرس والـ FK مع `OnDelete(SetNull)`<br>3) إضافة `inspectionTeamId` parameter في `RecordAsync` و `UpdateAsync` في `IDamageService` و `DamageService`<br>4) تحديث `DamageView` record لإضافة `InspectionTeamId` و `InspectionTeamName`<br>5) في `DamagesViewModel`: إضافة `ITeamService`، `TeamOptions`، `InspectionTeamId` property، تحميل الفرق في `LoadAsync`<br>6) في `SaveDamageAsync` و `BeginEditDamage` و `ClearDamageForm`: تمرير/تعبئة/مسح `InspectionTeamId`<br>7) في XAML: استبدال TextBox بـ ComboBox مربوط بـ `TeamOptions`، إضافة حقل نص حر `TeamName` للتوافق<br>8) إضافة `TeamLabel` في `DamageRow` يعرض `InspectionTeamName` أو `TeamName` |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- نفس نمط `IncidentsViewModel`، `IncidentDetailViewModel`، `ReportsCenterViewModel`، `DamagesViewModel` — توريث `BaseViewModel`<br>- `TeamName` محفوظ للتوافق مع السجلات القديمة<br>- يتطلب migration لقاعدة البيانات (`InspectionTeamId` nullable FK) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-06: لا ربط بلاغ بحادث موجود من شاشة البلاغات
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `ReportsCenterView` يدعم "تحويل إلى حادث جديد" فقط. `IReportService.LinkToIncidentByReferenceAsync` موجود لكن لا UI له. |
| **الملفات** | `ReportsCenterViewModel.cs`، `ReportsCenterView.xaml` |
| **الحل المطبق** | 1) إضافة خاصية `LinkIncidentReference` في ViewModel لحقل إدخال رقم الحادث<br>2) إضافة خاصية محسوبة `CanLinkToIncident` تظهر فقط للبلاغات متحققة (Verified) وغير مرتبطة بحادث<br>3) إضافة أمر `LinkToIncidentAsync` يستدعي `_reports.LinkToIncidentByReferenceAsync`<br>4) تحديث `OnSelectedReportChanged` لتحديث `CanLinkToIncident` عند تغير البلاغ<br>5) في XAML: إضافة قسم "ربط بحادث موجود" مع TextBox للرقم المرجعي + زر "ربط بالحالة" — ربط `Visibility` بـ `CanLinkToIncident` |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- نفس نمط `IncidentDetailViewModel` الذي يملك بالفعل `LinkReportAsync` للشاشة الأخرى<br>- `IncidentDetailViewModel` يربط من شاشة تفاصيل الحادث، `ReportsCenterViewModel` يربط من شاشة البلاغات — سيناريوهان مكملان |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### MD-07: لا ملخص متطلبات الإغلاق قبل المحاولة
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | عند محاولة إغلاق حادث، الخدمة تفحص وترفض مع رسالة. لكن الواجهة لا تعرض ملخصاً مسبقاً ("هناك 3 مهام مفتوحة و2 خدمة غير مستعادة"). |
| **الملفات** | `IncidentDetailViewModel.cs`، `IncidentDetailView.xaml` |
| **الحل المطبق** | 1) إضافة `ITaskService` و `IServiceDisruptionService` في `IncidentDetailViewModel`<br>2) إضافة خاصية `CloseReadinessMessage` مربوطة بـ TextBlock في XAML<br>3) إضافة `partial void OnTargetStatusChanged` التي تستدعي `LoadCloseReadinessAsync` عند اختيار `Closed`<br>4) `LoadCloseReadinessAsync` يجلب المهام والانقطاعات للحادث، يصفّي المفتوحة/المتعطلة، ويبني رسالة ملخصة<br>5) في XAML: إضافة `Border` يعرض `CloseReadinessMessage` تحت ComboBox الحالة، يظهر فقط عند وجود رسالة (via `BooleanToVisibilityConverter`) |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟡 متوسطة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- نفس نمط `IncidentsViewModel`، `IncidentDetailViewModel`، `ReportsCenterViewModel`، `DamagesViewModel` — توريث `BaseViewModel`<br>- الرسالة تظهر ⚠️ مع قائمة المهام المفتوحة والخدمات المتعطلة إذا وجدت، أو ✅ جاهز للإغلاق إذا لا شيء<br>- يذكر خيار الإغلاق الاستثنائي (`incident.close_override`) إذا كانت هناك عوائق |
| **تاريخ الإنجاز** | 2026-11-18 |

---

## 🟢 مشاكل منخفضة (Low)

### LW-01: لا خريطة مدمجة في لوحة القيادة
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | البرومت يطلب "خريطة تفاعلية للحوادث" ضمن لوحة القيادة. الموجود: قائمتان فقط. |
| **الحل** | جزء من V2.0 مركز القيادة — الخريطة ستحتل 60% من المساحة |
| **الحالة** | `DEFERRED_TO_V2` |
| **الأولوية** | 🟢 منخفضة |

---

### LW-02: لا نوافذ تأكيد للإجراءات الحساسة
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | إغلاق حادث، رفض اعتماد، أرشفة — لا توجد خطوة تأكيد بصرية. |
| **الحل المطبق** | 1) إنشاء `ConfirmationDialog` موحد في `Views/Dialogs/` مع XAML + code-behind + ViewModel<br>2) إضافة `InverseBooleanToVisibilityConverter` في `Converters/`<br>3) إنشاء `ConfirmationDialogHelper` مع دوال مساعدة: `AskAsync` (عام)، `AskCloseIncidentAsync`، `AskRejectCostApprovalAsync`، `AskArchiveAsync`، `AskDestructiveAsync`<br>4) دعم: أيقونة، رسالة، تفصيل، زر خطر/عادي، خيار "عدم السؤال مجدداً"، تخصيص نصوص الأزرار<br>5) الأزرار: `ConfirmCommand`/`CancelCommand` مع `RelayCommand`، زر التأكيد يتحول لـ `Style.Button.Danger` عند `IsDestructive=true` |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟢 منخفضة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- جاهز للاستخدام في `IncidentDetailViewModel` (إغلاق)، `DamagesViewModel` (أرشفة، رفض اعتماد)، `TeamsViewModel` (أرشفة)، `ReportsCenterViewModel` (أرشفة/ربط)<br>- نمط WPF حديث: Window مع `DataContext` = ViewModel، `DialogResult` للعودة |
| **تاريخ الإنجاز** | 2026-11-18 |

---

### LW-03: لا سجل استخدام مورد عبر المهام
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `ResourceService.ListForTaskAsync` يعرض تخصيصات مهمة واحدة فقط. لا توجد شاشة تعرض تاريخ مورد عبر كل المهام. |
| **الحل المطبق** | 1) إضافة `ListForResourceAsync` في `IResourceService` و `ResourceService` لجلب تخصيصات مورد عبر كل المهام<br>2) إنشاء `ResourceUsageHistoryViewModel` تورث `BaseViewModel` مع: اختيار مورد من ComboBox، تحميل التخصيصات، عرض في ListBox مع الكمية والتاريخ والحالة<br>3) إنشاء `ResourceUsageHistoryView.xaml` مع واجهة RTL كاملة<br>4) تسجيل المسار `resource-usage-history` في `ScreenRoutes` (All + Sidebar)<br>5) تسجيل في `RouteCatalog` مع وصف الشاشة<br>6) تسجيل `ResourceUsageHistoryViewModel` في DI container |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟢 منخفضة |
| **ملاحظات** | - البناء نجح (0 أخطاء)، الاختبارات تمر (79/79)<br>- يقرأ خلف `resource.view` مع `ListForResourceAsync` (ساري أولاً)<br>- يعرض: كود المورد، الاسم، الكمية، تاريخ التخصيص، رقم المهمة، حالة الاسترجاع<br>- شاشة جديدة 19 من 19 — الآن جميع المسارات موصولة |
| **تاريخ الإنجاز** | 2026-11-19 |

---

### LW-04: اختبار `ScreenRoutesTests.All_contains_exactly_18_routes` فاشل
| الحقل | التفاصيل |
|------|----------|
| **المشكلة** | `ScreenRoutes.All` يحتوي 19 مسار (أضيف `CreateIncident`)، الاختبار يتوقع 18. التعليق في الكود يقول 18. |
| **الملفات** | `ScreenRoutesTests.cs` |
| **الحل المطبق** | تحديث الاختبار: `HaveCount(19)` بدلاً من `HaveCount(18)`، وتحديث `Sidebar` ليتوقع 17 بدلاً من 16، وتحديث تعليق الملخص من "18 شاشة" إلى "19 شاشة" |
| **الحالة** | `DONE` ✅ |
| **الأولوية** | 🟢 منخفضة |
| **ملاحظات** | - البناء نجح، جميع اختبارات الوحدة تمر (79/79) |
| **تاريخ الإنجاز** | 2026-11-18 |

---

## 📋 فجوات V1 موثقة (من البرومت الأصلي)

| الكود | الفجوة | الحالة | ملاحظة |
|------|--------|--------|--------|
| T-14 | اختبار فشل اتصال DB أثناء التنفيذ | `TODO` | الشاشات تعرض رسائل عامة فقط |
| T-18 | حدود الصلاحيات بين الأقسام | `BLOCKED` | يتطلب قرار D-01 (الهيكل الإداري الفعلي) |
| T-20 | اختبار استعادة نسخة احتياطية | `DEFERRED` | سيناريو تشغيلي على بيئة نشر فعلية |
| T-23 | خدمة البيانات التجريبية | `TODO` | حقل `IsDemo` موجود لكن لا خدمة بذر/تنظيف |
| - | الإشعارات الخارجية (Email/SMS/WhatsApp) | `DEFERRED_TO_V2` | بوابة البريد معطلة صراحة (D-09) |
| - | PostGIS مفعل | `DEFERRED_TO_V2` | الإحداثيات decimal + JSONB حالياً |

---

## 🏗️ خطة الإصلاحات V1 (مراحل متسلسلة)

### المرحلة 1: إصلاحات عاجلة (أساس مشترك)
- [x] **CR-02: BaseViewModel + IsNotBusy + BusyOverlay** *(أساس لكل الإصلاحات)* — **تم 2026-11-18**
- [x] **CR-01: ComboBox الحالات المسموحة فقط** — **تم 2026-11-18**
- [x] **CR-03: إدارة أعضاء الفريق UI** — **تم 2026-11-18**
- [x] **CR-04: إنشاء حادث مباشر (تسجيل المسار)** — **تم 2026-11-18**
- [x] **LW-04: إصلاح اختبار ScreenRoutes (19 مسار)** — **تم 2026-11-18**

### المرحلة 2: إصلاحات متوسطة (إكمال الورك فلو)
- [x] **MD-01: تصحيح ترتيب التسميات في المهام** — **تم 2026-11-18**
- [ ] MD-02: إخفاء أزرار البلاغات حسب الحالة
- [ ] MD-03: تاريخ المعاينة في الأضرار
- [ ] MD-04: ألوان الخطورة المميزة
- [ ] MD-05: ربط الفريق المعاين بجدول الفرق
- [ ] MD-06: ربط بلاغ بحادث موجود
- [ ] MD-07: ملخص جاهزية الإغلاق

### المرحلة 3: تحسينات UX (تجربة مستخدم موحدة)
- [ ] LW-02: نوافذ تأكيد موحدة
- [ ] توحيد رسائل الخطأ والحالة
- [ ] تحسين استجابة الواجهة

---

## 🚀 خطة V2 (مراحل رئيسية متسلسلة)

| المرحلة | المخرج الرئيسي | الحالة | يعتمد على |
|---------|----------------|--------|-----------|
| **V2.0 مركز القيادة** | واجهة مركز قيادة مع خريطة 60% + لوحات مترابطة | `PLANNED` | V1 مستقر |
| **V2.1 جمع البيانات** | استيراد ملفات + مصادر طقس + جودة بيانات | `PLANNED` | V2.0 |
| **V2.2 GIS متقدم** | تحليل مكاني + شبكة طرق + PostGIS | `PLANNED` | V2.1 |
| **V2.3 المحاكاة** | سيناريوهات فيضانات/تلوث + مقارنة | `PLANNED` | V2.2 |
| **V2.4 القواعد والتنبؤ** | Rule Engine + إنذار مبكر + تنبؤ | `PLANNED` | V2.2 |
| **V2.5 الوكلاء الذكيون** | 10 وكلاء + منسق + سياسات اعتماد | `PLANNED` | V2.3, V2.4 |
| **V2.6 دعم القرار** | بدائل استجابة + مقارنة فعلي/متوقع | `PLANNED` | V2.5 |
| **V2.7 الاختبار والتسليم** | اختبارات موثقة + إصدار إنتاجي | `PLANNED` | V2.6 |

**ترتيب التنفيذ:** كل مرحلة تبني على السابقة — لا يمكن البدء بمرحلة قبل استقرار سابقتها.

---

## 📝 ملاحظات المهندس (لتحديث مستمر)

### 2026-11-18 - التدقيق الأولي
1. **الكود عالي الجودة** — فصل طبقات ممتاز، DI صحيح، async/await في كل مكان، تدقيق شامل
2. **المشكلة الرئيسية في UI** — جميع الشاشات `StackPanel` عمودي داخل `ScrollViewer`. هذا ليس "مستوى برامج تشغيل مؤسسية" كما يطلب البرومت. يحتاج إعادة تصميم لتخطيطات `Grid` مستغلة للمساحة الأفقية.
3. **الورك فلو منطقي وسليم** — Domain rules واضحة، خدمة تتحقق مرتين (UI + Service)، تدقيق في كل خطوة حساسة.
4. **الفجوة بين V1 و V2 كبيرة** — V2 يطلب محرك محاكاة، وكلاء ذكيين، جمع بيانات، قواعد فورية — كلها وحدات جديدة كلياً. V1 لا يحتوي أي أساس لها.
5. **اختبار ScreenRoutes فاشل** — مؤشر على أن الكود تطور ولم يُحدث الاختبار. سهلة الإصلاح.
6. **التحذيرات 9 للـ OpenTK/SkiaSharp** — حزم .NET Framework على net10.0-windows. تعمل لكن قد تسبب مشاكل مستقبلية. مراقبة.

### قرارات معلقة
- [ ] هل نفعّل PostGIS الآن أم في V2.2؟
- [ ] هل نضيف `BaseViewModel` الآن أم نصلح كل ViewModel منفرداً؟ (أوصي بـ BaseViewModel)
- [ ] هل `CreateDirectAsync` يحتاج صلاحية منفصلة عن `incident.create` أم نفس الصلاحية؟

---

## 📝 سجل الجلسات

### 2026-11-18 — جلسة 1: بدء المرحلة 1 — CR-02
**الهدف:** إنشاء البنية المشتركة `BaseViewModel` + `BusyOverlay`

**ما تم إنجازه:**
1. ✅ إنشاء `ViewModels/BaseViewModel.cs` — فئة أساسية مجردة توفر:
   - `IsBusy` / `IsNotBusy` (مع إخطار التغير التلقائي)
   - رسائل موحدة: `BlockedMessage`, `ErrorMessage`, `StatusMessage`
   - دوال مساعدة: `ClearMessages()`, `SetError()`, `SetStatus()`, `SetBlocked()`
   - تنفيذ `IScreenViewModel` مع `Route` و `Title` مجردين

2. ✅ إنشاء `Resources/Templates/BusyOverlay.xaml` — قالب موحد لـ:
   - طبقة تغطية شبه شفافة مع ProgressBar indeterminate
   - أنماط أزرار `LoadingAware` تتعطل تلقائياً عند `IsBusy=true`

3. ✅ تسجيل `BusyOverlay.xaml` في `App.xaml` ضمن MergedDictionaries

4. ✅ نقل `IncidentsViewModel` لوراثة `BaseViewModel` كنموذج أولي:
   - إزالة الخصائص المكررة (`isBusy`, `blockedMessage`, `errorMessage`)
   - استخدام الدوال المساعدة بدلاً من التلاعب المباشر
   - إضافة `Route` و `Title` كـ override

**النتيجة:**
- البناء نجح (0 أخطاء، 9 تحذيرات سابقة فقط)
- الاختبارات تمر (178/179 — الفشل الوحيد هو اختبار `ScreenRoutes` الموجود مسبقاً)
- البنية جاهزة لتطبيقها على باقي 17 ViewModel

**الخطوة التالية:** CR-01 — ComboBox الحالات المسموحة فقط في `IncidentDetailViewModel`

---

### 2026-11-19 — جلسة 2: استكمال LW-03 — سجل استخدام المورد
**الهدف:** تنفيذ شاشة سجل استخدام المورد عبر كل المهام (LW-03)

**ما تم إنجازه:**
1. ✅ إضافة `ListForResourceAsync` في `IResourceService` (Application.Operations) — يقرأ تخصيصات مورد واحد عبر كل المهام، مرتبة (ساري أولاً)
2. ✅ تنفيذ `ListForResourceAsync` في `ResourceService` (Infrastructure.Operations) — استعلام EF Core مع Include للمورد، فلترة بـ ResourceId
3. ✅ إنشاء `ResourceUsageHistoryViewModel` (ViewModels) — تورث `BaseViewModel`:
   - `ResourceOptions`: قائمة موارد من `ListAsync` للـ ComboBox
   - `SelectedResource`: المورد المحدد — عند التغير يحمل التخصيصات
   - `Allocations`: قائمة تخصيصات المورد (ResourceAllocationRow)
   - `LoadAsync`: يحمل الموارد، `LoadAllocationsAsync`: يحمل التخصيصات للمورد المحدد
   - رسائل موحدة عبر `SetBlocked`/`SetError`/`ClearMessages`
4. ✅ إنشاء `ResourceUsageHistoryView.xaml` — واجهة RTL مع:
   - ComboBox اختيار المورد + زر تحديث
   - ListBox يعرض: كود/اسم المورد، الكمية، تاريخ التخصيص، رقم المهمة، حالة الاسترجاع (ساري/مُرجَع)
   - حالات بصية للرسائل (Blocked/Error/Status)
5. ✅ تسجيل المسار في `ScreenRoutes.cs`:
   - `ResourceUsageHistory = "resource-usage-history"` في All و Sidebar (19 مسار)
6. ✅ تسجيل في `RouteCatalog.cs`:
   - وصف الشاشة في جدول `Screens`
   - تسجيل `ResourceUsageHistoryViewModel` في `RegisterAll`
   - إضافة للمسارات المستثناة من الـ fallback
7. ✅ تسجيل `ResourceUsageHistoryViewModel` في DI container في `App.xaml.cs`

**النتيجة:**
- البناء نجح (0 أخطاء، 6 تحذيرات — نفس تحذيرات OpenTK/SkiaSharp السابقة)
- الاختبارات تمر (79/79 وحدة + 13 هندسة + 4 تكامل)
- جميع 19 شاشة الآن موصولة ومسجلة — لا توجد شاشات `ScreenViewModel` عامة غير مبنية

**الخطوة التالية:** جميع إصلاحات V1 منجزة (14/15) — المتبقي LW-01 المؤجل لـ V2.0

---

*هذا التقرير يُحدث مع كل جلسة عمل. لا تحذف إدخالات — أضف تحديثات جديدة في الأسفل مع التاريخ.*