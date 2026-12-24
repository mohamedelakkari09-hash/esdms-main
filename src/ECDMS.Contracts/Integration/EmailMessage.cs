namespace ECDMS.Contracts.Integration;

/// <summary>
/// رسالة بريد إلكتروني كما تُعرَّف في عقود التكامل — لا إرسال فعلي في V1
/// (قيد نطاق V1: الإشعارات داخل التطبيق فقط، docs/phase-0/02-scope-v1.md).
/// </summary>
public sealed record EmailMessage(string To, string Subject, string Body, bool IsHtml = false);
