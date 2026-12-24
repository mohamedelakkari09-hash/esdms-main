namespace ECDMS.Domain.Enums;

/// <summary>حالة تآكل الأصل — تُستخدم لتحديد متى يحتاج استبدال أو صيانة كبرى (V2 المرحلة الأولى).</summary>
public enum ResourceLifeCycleCondition
{
    Excellent, // ممتاز — مثل الجديد
    Good,      // جيد —صافٍ للعمل بدون تحفظات
    Fair,      // مقبول — يحتاج متابعة دورية
    Poor,      // سيئ — يحتاج صيانة قريبة أو استبدال
    OutOfService, // خارج الخدمة — غير صالح للاستخدام حتى الصيانة
}
