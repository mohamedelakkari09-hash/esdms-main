using ECDMS.Application.Navigation;
using ECDMS.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ECDMS.Desktop.Navigation;

/// <summary>
/// جدول مسارات الشاشات: يربط كل مسار دائم بمصنع إنشائه مرة واحدة عند الإقلاع.
/// الوصف/الأيقونة/حالة التوفّر مأخوذة من docs/phase-0/06-ui-design.md.
/// </summary>
public static class RouteCatalog
{
    private sealed record ScreenMeta(string Route, string Title, string Icon, string Description, string Availability);

    private static readonly IReadOnlyList<ScreenMeta> Screens =
    [
        new(ScreenRoutes.Dashboard, "لوحة القيادة", "🏠",
            "المؤشرات التنفيذية: الحوادث النشطة، الخطورة، المهام، خدمات الاستجابة.",
            "مبنية ومفعّلة: 12 مؤشراً محسوباً باستعلامات مباشرة وقت الفتح (T-24) — بلاطة بلا " +
            "صلاحية تظهر بسببها لا برقم مُفترض — مع آخر البلاغات والحوادث وزمن الاستجابة."),
        new(ScreenRoutes.ReportsCenter, "مركز البلاغات", "📥",
            "استقبال البلاغات وفحصها وتحويلها إلى حوادث.",
            "مبنية ومفعّلة: البلاغات من القاعدة برقم فريد RPT-… ودورة مراجعة/استكمال/قرار، " +
            "وتحويل يمنع التكرار ونظائر تُقترح عند الإنشاء لا تمنعه (phase-0/04 ج)."),
        new(ScreenRoutes.Incidents, "سجل الحوادث", "⚠️",
            "ملف كل حادث ودورة حياته من التأكيد حتى الإغلاق.",
            "مبنية ومفعّلة: الحوادث الفعلية INC-… مع الحالة والخطورة، والتفاصيل تفتح بمسار فرعي حامل المعرّف."),
        new(ScreenRoutes.CreateIncident, "إنشاء حادث", "🆕",
            "تسجيل حادث جديد وتحويله من بلاغ مع تسجيل تفاصيله ومرفقاته.",
            "مبنية ومفعّلة: إنشاء حادث برقم مرجعي INC-… مع نوع الحادث والخطورة والوصف والموقع — يُحوَّل من بلاغ أو يُنشأ مباشرة."),
        new(ScreenRoutes.IncidentDetail, "تفاصيل الحادث", "📄",
            "شاشة فرعية تُفتح من سجل الحوادث لعرض ملف الحادث كاملاً.",
            "مبنية ومفعّلة: سجل انتقالات إضافة-فقط، وانتقالات خلف جدول القواعد، وتغيير خطورة بسبب مدوَّن، وربط بلاغ بالرقم المرجعي."),
        new(ScreenRoutes.Map, "خريطة الحوادث", "🗺️",
            "عرض مواقع الحوادث والمرافق المتأثرة وقياس المسافات.",
            "مبنية ومفعّلة: Mapsui مع طبقة OSM محلية MBTiles (حزمة الأداة tools/map) " +
            "وأونلاين موسوم كاحتياط، ونقاط حوادث/بلاغات بتصفية بالخطورة وقياس مسافات " +
            "خلف map.view/map.measure (قرار D-07)."),
        new(ScreenRoutes.Risk, "تقييم المخاطر", "⚖️",
            "محرك معايير قابل للتهيئة مع توثيق التعديل اليدوي.",
            "مبنية ومفعّلة: معايير البذر الموزونة بنتيجة آلية على 100، ويدوية لا تُحفظ بلا سبب، " +
            "والأحدث يبطل السابق والاعتماد خلف risk.approve."),
        new(ScreenRoutes.Damages, "الأضرار والمعاينات", "💥",
            "سجل الأضرار والصور والتقديرات وحالة الإصلاح.",
            "مبنية ومفعّلة: أضرار بأرقام DMG-… مع خطورة وتقديرات وحالة معالجة، واعتماد التكلفة " +
            "يقفل التعديل والأرشفة ولا حذف جسدي (R-07)."),
        new(ScreenRoutes.Teams, "الفرق والموارد", "👥",
            "فرق البلدية وأعضاؤها والمركبات والمعدات والمخزون.",
            "مبنية ومفعّلة: فرق بأعضائها وإتاحتها (team.view/manage/update_availability) ومخزون " +
            "برصيد متاح؛ التخصيص والاسترجاع من شاشة المهام، ولا حذف جسدي (R-07)."),
        new(ScreenRoutes.Tasks, "المهام والتكليفات", "📋",
            "إسناد المهام ومواعيدها وتقارير الإنجاز والتصعيد.",
            "مبنية ومفعّلة: مهام TSK-… خلف جدول القواعد النشط (R-01) مع إسناد واعتماد إنجاز " +
            "وتخصيص موارد يمنع التجاوز (T-06/T-07/T-08)."),
        new(ScreenRoutes.Services, "الخدمات البلدية", "🛣️",
            "الخدمات المتأثرة بالحوادث وخطة استعادتها.",
            "مبنية ومفعّلة: انقطاعات الخدمات المتأثرة باستعادة تملأ وقتها في المعاملة — " +
            "وفحص R-02 عند إغلاق الحادث يشترط استعادة كل خدماته المتأثرة."),
        new(ScreenRoutes.Coordination, "الجهات والتنسيق", "🤝",
            "دليل الجهات وطلبات الدعم والمراسلات الواردة.",
            "مبنية ومفعّلة: دليل جهات خارجية ببذر أولي وتحرير خلف refdata.manage (اسم فريد " +
            "بقيد تدقيق)، وطلبات EXT-… برد وإغلاق موثّقين (T-09/T-10) — تسجيل يدوي فقط " +
            "بلا إرسال آلي (D-09)."),
        new(ScreenRoutes.Reports, "التقارير", "📊",
            "تقارير قابلة للطباعة والتصدير PDF وExcel.",
            "مبنية ومفعّلة: كتالوج 11 تقريراً باستعلامات حيّة للفترة، معاينة ثم تصدير " +
            "PDF (QuestPDF Community) وExcel (ClosedXML MIT) من الكيان المبني نفسه (T-16/D-08) — " +
            "وكل تقرير خلف صلاحيته برفض معلن."),
        new(ScreenRoutes.Notifications, "الإشعارات", "🔔",
            "إشعارات داخل التطبيق وسجل حالة الإرسال.",
            "مبنية ومفعّلة: صندوق داخل التطبيق فقط (D-09) — تكليفات المهام وتنبيهات التأخر " +
            "من الاستحقاقات الفعلية بعتبة alerts.overdue_hours بلا تكرار، وتعليم القراءة خلف " +
            "notif.view لصندوق المستخدم وحده؛ لا بريد ولا SMS في V1."),
        new(ScreenRoutes.UsersRoles, "المستخدمون والصلاحيات", "👤",
            "إدارة المستخدمين والأدوار ومصفوفة الصلاحيات.",
            "مبنية ومفعّلة: حسابات فعلية من القاعدة مع صلاحية user.manage، ومصفوفة الأدوار × الصلاحيات " +
            "تُحرَّر بصلاحية role.manage مع قيد تدقيق قبل/بعد وحماية منح الصلاحيات الإدارية (phase-0/08)."),
        new(ScreenRoutes.Settings, "إعدادات النظام", "⚙️",
            "إعدادات التشغيل وقواعد الانتقال والتنبيهات.",
            "مبنية ومفعّلة: الإعدادات الفعلية من system_settings تُقرأ وتُحرَّر خلف " +
            "settings.manage بقيد تدقيق قبل/بعد — والخدمات تستهلك القيم وقت الاستعمال."),
        new(ScreenRoutes.Audit, "سجل التدقيق", "🛡️",
            "سجل غير قابل للتعديل لكل الإجراءات الحساسة.",
            "مبنية ومفعّلة: قراءة فقط خلف audit.view بفلاتر فعل/مستخدم وحد صفحة 100 — " +
            "الجدول append-only على مستوى القاعدة ولا يُعدَّل من الشاشة."),
        new(ScreenRoutes.ReferenceData, "البيانات المرجعية", "🗂️",
            "أنواع الحوادث والخدمات والقنوات والقوائم القابلة للتحرير.",
            "مبنية ومفعّلة: القوائم المزروعة تُعرض وتُحرَّر بصلاحية refdata.manage، والحذف الجسدي " +
            "مقتصراً على sys_admin بسجل تدقيق (وثائق phase-0/07 أ5)."),
        new(ScreenRoutes.ResourceUsageHistory, "سجل استخدام المورد", "📦",
            "تاريخ تخصيصات مورد واحد عبر كل المهام عبر الزمن.",
            "مبنية ومفعّلة: يقرأ تخصيصات مورد من القاعدة (الساري أولاً) مع المهمة والكمية وتاريخ التخصيص/الاسترجاع — خلف resource.view."),
        new(ScreenRoutes.ResourceImport, "استيراد الموارد", "📥",
            "استيراد جماعي للمخزون الأولي من ملف Excel/CSV — إدخال جميع أصول البلدية دفعة واحدة.",
            "مبنية ومفعّلة: تحميل ملف (xlsx/csv)، تحليل الصفوف، upsert لكل كود، وتسجيل الأخطاء دون إسقاط الدفعة — خلف resource.manage."),
    ];

    /// <summary>وصف مسار للقائمة الجانبية (يُستخدم في الشاشات العامة).</summary>
    public static (string Title, string Icon) Describe(string route)
    {
        var meta = Screens.FirstOrDefault(s => s.Route == route)
            ?? throw new RouteNotFoundException(route);
        return (meta.Title, meta.Icon);
    }

    /// <summary>يسجّل كل المسارات (18) في خدمة التنقل — يُستدعى مرة عند الإقلاع.</summary>
    public static void RegisterAll(INavigationService navigation, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(services);

        navigation.Register(ScreenRoutes.Login, _ => services.GetRequiredService<LoginViewModel>());

        // شاشتان مبنيتان فعلياً في المرحلة الثانية — بيانات حقيقية لا صفحات حالة.
        navigation.Register(ScreenRoutes.UsersRoles, _ => services.GetRequiredService<UsersRolesViewModel>());
        navigation.Register(ScreenRoutes.ReferenceData, _ => services.GetRequiredService<ReferenceDataViewModel>());

        // شاشات دورة الحوادث (المرحلة الثالثة) — التفاصيل تُفتح بمعريّد حامل المعامل.
        navigation.Register(ScreenRoutes.ReportsCenter, _ => services.GetRequiredService<ReportsCenterViewModel>());
        navigation.Register(ScreenRoutes.Incidents, _ => services.GetRequiredService<IncidentsViewModel>());
        navigation.Register(ScreenRoutes.CreateIncident, _ => services.GetRequiredService<CreateIncidentViewModel>());
        navigation.Register(ScreenRoutes.Risk, _ => services.GetRequiredService<RiskViewModel>());

        // شاشات العمليات (المرحلة الرابعة) — بيانات فعلية من خدمات العمليات.
        navigation.Register(ScreenRoutes.Teams, _ => services.GetRequiredService<TeamsViewModel>());
        navigation.Register(ScreenRoutes.Tasks, _ => services.GetRequiredService<TasksViewModel>());
        navigation.Register(ScreenRoutes.Damages, _ => services.GetRequiredService<DamagesViewModel>());
        navigation.Register(ScreenRoutes.Services, _ => services.GetRequiredService<ServicesViewModel>());

        // شاشة التنسيق (المرحلة الخامسة).
        navigation.Register(ScreenRoutes.Coordination, _ => services.GetRequiredService<CoordinationViewModel>());

        // سجل استخدام المورد (LW-03).
        navigation.Register(ScreenRoutes.ResourceUsageHistory, _ => services.GetRequiredService<ResourceUsageHistoryViewModel>());

        // استيراد الموارد الجماعي (V2 المرحلة الأولى).
        navigation.Register(ScreenRoutes.ResourceImport, _ => services.GetRequiredService<ResourceImportViewModel>());

        // لوحة القيادة (المرحلة السادسة) — 12 مؤشراً حيّاً من قاعدة البيانات.
        navigation.Register(ScreenRoutes.Dashboard, _ => services.GetRequiredService<DashboardViewModel>());

        // مركز التقارير (المرحلة السادسة — D-08).
        navigation.Register(ScreenRoutes.Reports, _ => services.GetRequiredService<ReportsViewModel>());

        // صندوق الإشعارات داخل التطبيق (المرحلة السادسة — D-09).
        navigation.Register(ScreenRoutes.Notifications, _ => services.GetRequiredService<NotificationsViewModel>());

        // خريطة الحوادث (المرحلة الخامسة).
        navigation.Register(ScreenRoutes.Map, _ => services.GetRequiredService<MapViewModel>());
        navigation.Register(ScreenRoutes.IncidentDetail, parameter =>
        {
            var viewModel = services.GetRequiredService<IncidentDetailViewModel>();
            viewModel.SetIncident(parameter switch
            {
                Guid id => id,
                string text when Guid.TryParse(text, out var parsed) => parsed,
                _ => null,
            });
            return viewModel;
        });

        // شاشتا المنصة الإداريتان (المرحلة السادسة): إعدادات بقيد تدقيق وسجل قراءة فقط.
        navigation.Register(ScreenRoutes.Settings, _ => services.GetRequiredService<SettingsViewModel>());
        navigation.Register(ScreenRoutes.Audit, _ => services.GetRequiredService<AuditViewModel>());

        // كل مسار لم يُبنَ بعد يحصل على شاشة عامة تصرّح بحالة التوفّر (قاعدة 19).
        foreach (var meta in Screens)
        {
            if (meta.Route is ScreenRoutes.UsersRoles or ScreenRoutes.ReferenceData
                or ScreenRoutes.ReportsCenter or ScreenRoutes.Incidents
                or ScreenRoutes.CreateIncident or ScreenRoutes.IncidentDetail or ScreenRoutes.Risk
                or ScreenRoutes.Teams or ScreenRoutes.Tasks
                or ScreenRoutes.Damages or ScreenRoutes.Services
                or ScreenRoutes.Coordination or ScreenRoutes.Map
                or ScreenRoutes.Notifications or ScreenRoutes.Dashboard
                or ScreenRoutes.Reports                 or ScreenRoutes.Settings or ScreenRoutes.Audit
                or ScreenRoutes.ResourceUsageHistory or ScreenRoutes.ResourceImport)
            {
                continue;
            }

            navigation.Register(
                meta.Route,
                _ => new ScreenViewModel(meta.Route, meta.Title, meta.Icon, meta.Description, meta.Availability));
        }
    }
}
