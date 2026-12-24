# 07 — النموذج الأولي لقاعدة البيانات (PostgreSQL)

## أ. المبادئ

1. **PostgreSQL 16/17** + EF Core 10 + Npgsql. Migrations منظمة من `ECDMS.Infrastructure`.
2. ترميز UTF-8 كامل؛ أسماء جداول `snake_case`؛ مفاتيح UUID (`gen_random_uuid()`) للمعرفات + أعمدة مرجعية نصية فريدة.
3. **Append-only** لـ: `incident_status_history`, `audit_logs`, `task_history` — لا UPDATE/DELETE (يُفرض عبر صلاحيات قاعدة + تطبيق).
4. الأعمدة الموحدة في كل جدول رئيسي: `id uuid PK`, `reference_no text UNIQUE`, `created_at timestamptz`, `created_by uuid FK→users`, `updated_at`, `updated_by`, `row_version xid/bigint` (أمانة عرض), `is_archived bool`, `source_kind text` (EmployeeInput/Report/Citizen/External/FileImport/FieldAssessment/Official/Imported), `verification_level text` (Unverified/Verified/Official), `is_demo bool`.
5. **حذف فعلي:** نادر — عبر `is_archived`؛ الحذف الجسدي مسموح فقط لجداول الارتباط والبيانات المرجعية ومن قبل `sys_admin` مع سجل تدقيق.
6. كل معاملة مركبة (إنشاء حادث + ربط بلاغ + تدقيق) في معاملة EF واحدة.
7. كلمات المرور: `password_hash` بصيغة مُصدّرة (PBKDF2-SHA256, iterations, salt) — نص غير مرجّع، لا نص واضح.

## ب. ERD (نظرة عامة)

```mermaid
erDiagram
    Users ||--o{ UserRoles : has
    Roles ||--o{ UserRoles : has
    Roles ||--o{ RolePermissions : grants
    Permissions ||--o{ RolePermissions : in
    Organizations ||--o{ Departments : owns
    Departments ||--o{ Users : employs

    IncidentReports }o--|| Incidents : "converted/linked (ReportIncidents)"
    Incidents ||--o{ IncidentStatusHistory : logs
    Incidents ||--o{ RiskAssessments : assessed_by
    Incidents ||--o{ DamageAssessments : damages
    Incidents ||--o{ Tasks : spawns
    Incidents ||--o{ ServiceDisruptions : affects
    Incidents ||--o{ ExternalCoordinationRequests : refers
    Incidents ||--o{ Decisions : decided_in
    Incidents ||--o{ Attachments : has
    IncidentTypes ||--o{ Incidents : classifies

    Teams ||--o{ TeamMembers : has
    Users ||--o{ TeamMembers : joins
    Teams ||--o{ Tasks : assigned
    Users ||--o{ Tasks : accountable
    Resources ||--o{ ResourceAllocations : allocated
    Tasks ||--o{ ResourceAllocations : consumes
    Tasks ||--o{ TaskHistory : logs
    MunicipalServices ||--o{ ServiceDisruptions : disrupted
    Organizations ||--o{ ExternalCoordinationRequests : contacted
    Users ||--o{ Notifications : receives
    Users ||--o{ AuditLogs : actor
```

## ج. الجداول الرئيسية (أعمدة جوهرية)

### 1) الهوية والصلاحيات
| الجدول | أعمدة رئيسية | ملاحظات |
|--------|--------------|---------|
| `organizations` | name_ar, type(Municipality/External), contact_info | municipality واحدة + جهات خارجية |
| `departments` | organization_id, name_ar, parent_id | شجرة إدارية قابلة للتهيئة |
| `users` | username UNIQUE, full_name, department_id, password_hash, is_active, failed_attempts, locked_until, last_login_at | قفل بعد 5 محاولات (15 دقيقة) |
| `roles` | code UNIQUE, name_ar, is_system | قابل للإضافة |
| `permissions` | code UNIQUE (`module.action`), name_ar | جدول ثابت موثق |
| `user_roles`, `role_permissions` | جداول ارتباط | |
| `user_sessions` | user_id, token_hash, expires_at, revoked_at | انتهاء جلسة + إعادة مصادقة |

### 2) البلاغات والحوادث
| الجدول | أعمدة رئيسية | ملاحظات |
|--------|--------------|---------|
| `incident_reports` | reference_no (`RPT-…`), received_at, channel, reporter_name/contact, incident_type_id, description, address, lat, lon, source_kind, completeness_score, verification_status, assigned_to, incident_id NULL, is_demo | القناة من ReferenceData |
| `report_incidents` | report_id, incident_id, link_kind(Converted/Related) | يدعم عدة بلاغات لحادث |
| `incident_types` | code, name_ar, parent_id, category(Natural/Environmental/Infrastructure/Multi), is_active, sort | شجرة + حقول تخصصية JSONB `custom_fields_schema` |
| `incidents` | reference_no (`INC-…`), incident_type_id, title, description, address, lat, lon, geo_area (JSONB حدود/نطاق), severity, status, started_at, discovered_at, department_id, responsible_user_id, lead_team_id, response_started_at, closed_at, close_reason, reopen_reason, is_demo | فهارس: (status), (severity), (created_at), (lat,lon), gin على geo_area |
| `incident_status_history` | incident_id, from_status, to_status, changed_by, changed_at, reason, notes, attachment_ids | **append-only** |
| `status_transition_rules` | from_status, to_status, required_permission, requires_reason, required_checks JSONB, is_active | قابلة للتهيئة |
| `incident_custom_values` | incident_id, field_key, value_text/num/bool/JSONB | حقول التصنيفات المتخصصة |

### 3) التقييم والأضرار
| الجدول | أعمدة رئيسية | ملاحظات |
|--------|--------------|---------|
| `risk_criteria` | code, name_ar, weight, max_score, is_active | معايير قابلة للتهيئة |
| `risk_assessments` | incident_id, kind(Initial/Field/Approved), criteria_scores JSONB, auto_score, manual_score, manual_override_reason, assessed_by, assessed_at, approved_by, approved_at, is_stale | التسلسل: آخر تقييم = الأحدث |
| `damage_assessments` | reference_no (`DMG-…`), incident_id, damage_type, asset_id, location_desc, lat/lon, severity, inspected_at, team_name, description, est_initial_cost, est_final_cost, cost_source, reliability, required_action, remediation_status, photos_before[], photos_after[] | ميزان مالي أولي ≠ نهائي (حقلان + مصدر) |
| `affected_assets` | code, name_ar, category(Road/Drainage/Park/Lighting/Building/External), geo JSONB, owning_org | أصل جغرافي مرجع |

### 4) الفرق والموارد والمهام
| الجدول | أعمدة رئيسية | ملاحظات |
|--------|--------------|---------|
| `teams` | code, name_ar, specialty, department_id, status(Available/Deployed/OffDuty), current_lat/lon (اختياري + source) | |
| `team_members` | team_id, user_id, role_in_team, assigned_from/to | |
| `resources` | code, name_ar, kind(Vehicle/Tool/Material/Equipment), quantity_total, quantity_available, status, owner_org(Internal/External), storage_location, is_mine | `owner_org=External` → لا يُخصّص، يُطلب دعمه فقط |
| `resource_allocations` | resource_id, task_id, qty, allocated_at, allocated_by, returned_at, status | قيد فريد يمنع التخصيص الزائد: CHECK + تحقق تطبيقي بمعاملة |
| `tasks` | reference_no (`TSK-…`), incident_id, title, description, team_id, assignee_id, priority, due_at, status, requirements, completion_report, delay_reason, approved_by/at | فهرس (status, due_at) للتنبيهات |
| `task_history` | task_id, from_status, to_status, by, at, reason | append-only |

### 5) الخدمات والتنسيق والإشعارات والتدقيق
| الجدول | أعمدة رئيسية | ملاحظات |
|--------|--------------|---------|
| `municipal_services` | code, name_ar, category(Roads/Drainage/Waste/Parks/Lighting/Buildings/Other), department_id, owner_type(Municipal/External), external_org_id NULL, is_active | |
| `service_disruptions` | service_id, incident_id, impact_scope, responsible_unit, planned_action, outage_start, restored_at, status, notes | |
| `external_organizations` | name_ar, jurisdiction, contact_person, phones, emails, obligations | دليل الجهات |
| `external_coordination_requests` | reference_no (`EXT-…`), org_id, incident_id, support_type, letter_no, referred_at, responded_at, status(Requested/Received/Declined/Ongoing/Closed), requested_by, response_notes | لا إرسال آلي |
| `notifications` | user_id, type, title, body, incident_id/task_id, is_read, created_at | داخل التطبيق |
| `notification_outbox` | dedup_key UNIQUE, channel, payload, attempts, next_attempt_at, last_error, status | منع تكرار الإرسال عند التوسّع |
| `decisions` | reference_no (`DEC-…`), subject_kind/subject_id, title, body, issued_by, decided_by, decision(Approved/Rejected), decided_at, attachments | |
| `attachments` | owner_kind/owner_id, file_name, stored_path, mime, size, sha256, uploaded_by, scanned_status | فحص نوع/حجم/محتوى قبل القبول |
| `audit_logs` | at, user_id, action, entity_type, entity_id, before/after JSONB, reason, ip/app_version | **append-only** — لا تعديل للمستخدم العادي |
| `system_settings` | key UNIQUE, value JSONB, is_sensitive, updated_by/at | إعدادات تشغيل |
| `reference_data` | rtype, code, name_ar, name_en NULL, is_active, sort, extra JSONB | قوائم قابلة للتحرير |

## د. الفهارس الأساسية (بالإضافة للتفرّد)

```
incidents(status, severity, created_at DESC)
incidents(department_id), incidents(incident_type_id)
incident_reports(verification_status, received_at DESC), gist(geo_point lat/lon)
tasks(status, due_at), tasks(incident_id), tasks(assignee_id, status)
audit_logs(entity_type, entity_id), audit_logs(at DESC), audit_logs(user_id, at DESC)
damage_assessments(incident_id), service_disruptions(service_id, status)
resource_allocations(resource_id) WHERE returned_at IS NULL
```

## هـ. الترحيلات والبيانات

- `dotnet ef migrations add <Name> -p src/ECDMS.Infrastructure` — كل ترحيل مراجع وقابل للتكرار، مع `Down`.
- **بيانات الترحيل (Lookup)**: حالات، صلاحيات، أنواع أزمة أولية، خدمات — داخل Migration `[HasData]` أو SQL صريح.
- **البيانات التجريبية:** منفصلة تمامًا في `scripts/seed-demo.sql` وتُحذف بـ`DELETE FROM … WHERE is_demo = true`؛ كل سجل تجريبي `is_demo=true` ومرجعه موسوم (مثل `RPT-DEMO-…`).
- **النسخ الاحتياطي:** `pg_dump` مجدول يومي + WAL، نسخة خارج الموقع، **اختبار استعادة ربع سنوي** موثّق في `docs/operations/backup-restore.md` (معيار A21).

## و. توسعة PostGIS (لا V1، لكن تصمم البنية من الآن)

- العمود `geo_area jsonb` + `lat/lon numeric` يكفيان V1.
- لاحقًا: `ALTER TABLE … ADD COLUMN geom geometry(Point,4326)` + `CREATE INDEX … USING gist(geom)` وتوليد `geom` من `lat/lon` — دون كسر المخطط الحالي (D-04).
