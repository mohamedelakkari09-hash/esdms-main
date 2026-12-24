# 08 — الأدوار والصلاحيات (مصفوفة أولية)

> هذه الأدوار **أولية قابلة للتهيئة**؛ الهيكل الإداري الفعلي واللوائح المعمول بها تُعتمد بعد التحقق
> من البلدية (قرار مفتوح D-01). الصلاحيات تُفرض في طبقة الخدمات (`IPermissionService`)،
> وإخفاء عناصر الواجهة تحسين بصري فقط لا يُعد ضمانًا.

## أ. جدول الأدوار العشرة الأولي

| Code | الدور | الوصف | نطاق الوصول |
|------|-------|-------|-------------|
| `sys_admin` | مسؤول النظام | يدير المستخدمين والإعدادات والبيانات المرجعية | كل السجلات + إعدادات |
| `ops_manager` | مدير مركز العمليات | اعتماد التقييمات والقرارات والإغلاق الاستثنائي | كل السجلات (قراءة/قرار) |
| `reports_officer` | مسؤول البلاغات | استقبال البلاغات والتحقق الأولي والتحويل | البلاغات + الحوادث المرتبطة |
| `field_verifier` | محقق/معاين ميداني | التحقق الميداني وتقييم الخطورة الأولي وتقييم الأضرار | المهام والمعاينات المُسندة |
| `team_lead` | قائد فريق | إدارة مهام فريقه وتقرير الإنجاز | فريقه وأسئلته |
| `resources_officer` | مسؤول الموارد | المخزون والتخصيص | الموارد + المهام المتصلة |
| `services_officer` | مسؤول الخدمات البلدية | الخدمات المتأثرة والاستعادة | الوحدة |
| `liaison_officer` | منسق الجهات | دليل الجهات وطلبات الدعم والمراسلات | التنسيق |
| `auditor` | مدقق داخلي | قراءة كل شيء + التدقيق والتصدير | قراءة فقط شاملة |
| `viewer` | مطلّع | صلاحية مشاهدة محدودة | قراءة فقط (تقارير) |

## ب. كتالوج الصلاحيات (`module.action`)

| الوحدة | الصلاحيات |
|--------|-----------|
| البلاغات | `report.create`, `report.edit`, `report.review`, `report.verify`, `report.convert`, `report.view_all` |
| الحوادث | `incident.create`, `incident.edit`, `incident.view`, `incident.transition`, `incident.change_severity`, `incident.assign`, `incident.close`, `incident.close_override`, `incident.reopen` |
| التقييم | `risk.assess`, `risk.approve`, `risk.override` |
| الأضرار | `damage.record`, `damage.edit`, `damage.approve_cost` |
| الفرق | `team.view`, `team.manage`, `team.update_availability` |
| الموارد | `resource.view`, `resource.manage`, `resource.allocate`, `resource.release` |
| المهام | `task.create`, `task.assign`, `task.update_status`, `task.report_completion`, `task.approve` |
| الخدمات | `service.view`, `service.manage`, `service.restore` |
| التنسيق | `liaison.view`, `liaison.create_request`, `liaison.record_response` |
| الخريطة | `map.view`, `map.measure` |
| التقارير | `report_gen.view`, `report_gen.export` |
| الإشعارات | `notif.view`, `notif.send_internal`, `notif.manage_channels` |
| التدقيق | `audit.view`, `audit.export` |
| الإدارة | `user.manage`, `role.manage`, `settings.manage`, `refdata.manage`, `demo.seed` |
| المرفقات | `attachment.upload`, `attachment.delete` |

## ج. مصفوفة الأدوار × الصلاحيات (✔ = مسموح، **ب** = بموافقة/اعتماد، — = محظور)

| الصلاحية | sys_admin | ops_manager | reports_officer | field_verifier | team_lead | resources_officer | services_officer | liaison_officer | auditor | viewer |
|----------|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| report.create/edit/review | ✔ | ✔ | ✔ | ✔ | — | — | — | — | — | — |
| report.verify/convert | ✔ | ✔ | ✔ | — | — | — | — | — | — | — |
| incident.create/edit | ✔ | ✔ | ✔ | ✔ | — | — | — | — | — | — |
| incident.view (الكل) | ✔ | ✔ | ✔ | — | — | — | — | — | ✔ | — |
| incident.transition | ✔ | ✔ | ✔ | ✔ | ب | — | — | — | — | — |
| incident.change_severity | ✔ | ✔ | ب | ✔ | — | — | — | — | — | — |
| incident.assign | ✔ | ✔ | ✔ | — | — | — | — | — | — | — |
| incident.close | ✔ | ✔ | ب | — | — | — | — | — | — | — |
| incident.close_override | ✔ | ب | — | — | — | — | — | — | — | — |
| incident.reopen | ✔ | ✔ | — | — | — | — | — | — | — | — |
| risk.assess | ✔ | ✔ | ✔ | ✔ | ✔ | — | — | — | — | — |
| risk.approve/override | ✔ | ✔ | — | — | — | — | — | — | — | — |
| damage.record/edit | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | — | — |
| damage.approve_cost | ✔ | ب | — | — | — | — | ب | — | — | — |
| team.view/manage | ✔ | ✔ | ✔ | ✔ | فريقه | ✔ | ✔ | ✔ | ✔ | ✔ |
| resource.manage | ✔ | ✔ | — | — | — | ✔ | — | — | ✔ | — |
| resource.allocate/release | ✔ | ✔ | — | — | ب | ✔ | — | — | — | — |
| task.create/assign | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | — |
| task.update_status/completion | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | — |
| task.approve | ✔ | ✔ | — | — | ب | — | ب | — | — | — |
| service.manage/restore | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | ✔ | — |
| liaison.create_request/record_response | ✔ | ✔ | ✔ | — | — | — | — | ✔ | ✔ | — |
| map.view/measure | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| report_gen.view/export | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| notif.send_internal | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | — |
| audit.view/export | ✔ | ✔ | — | — | — | — | — | — | ✔ | — |
| user.manage/role.manage | ✔ | — | — | — | — | — | — | — | — | — |
| settings.manage/refdata.manage | ✔ | ب | — | — | — | — | — | — | — | — |
| attachment.upload | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ | — | — |
| attachment.delete | ✔ | — | ب | — | — | — | — | — | — | — |

**ملاحظات:**
- **ب** = يحتاج اعتماد/موافقة دور أعلى ضمن نفس العملية، ويُسجّل القرار في `decisions` أو سبب إلزامي.
- **فريقه** = نطاق محدود بسجلات فريق المستخدم (نطاق إضافي فوق الصلاحية العامة).
- `viewer` يرى فقط ما يسمح به إخفاؤه الفعلي في الاستعلام (يُفرض في الخدمة: يقرأ السجلات المعروضة بحقلا `visibility=Public` مثلاً — تُضبط لاحقًا؛ في V1: يقرأ الحوادث والبلاغات دون حساسية).
- **الصلاحيات الإدارية** (`user.manage`, `role.manage`, `settings.manage`, `audit.export`, `demo.seed`) مقصورة على `sys_admin` و`ops_manager` (ب) — ولا يمنحها أي دور جديد دون مراجعة.

## د. قواعد فرض الصلاحيات

1. كل خدمة تطبيقية تبدأ بـ`await _permissions.EnsureAsync(user, "incident.close")`؛ الفشل = `ForbiddenException` → رسالة عربية + سجل في `audit_logs` (محاولة غير مسموحة).
2. فحص النطاق (Department/Team) بعد فحص الصلاحية العامة.
3. **جلسات:** انتهاء بعد 30 دقيقة خمول (قابل للتهيئة)، إعادة مصادقة للأعمال الحساسة (قرارات/إغلاق/صلاحيات) خلال 5 دقائق من آخر إدخال.
4. الجداول القابلة للتهيئة (`roles`, `role_permissions`, `status_transition_rules`, `risk_criteria`) تُحرر من شاشة الإعدادات مع تدقيق كل تعديل.
5. اختبارات حدود إلزامية لكل صلاحية حرجة (انظر [09-acceptance-tests.md](09-acceptance-tests.md) قسم الصلاحيات).
