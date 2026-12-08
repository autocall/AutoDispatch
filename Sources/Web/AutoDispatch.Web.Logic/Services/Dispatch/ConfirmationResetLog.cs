using AutoDispatch.Dtos.Enums;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Data.Entities.Dispatch;

namespace AutoDispatch.Web.Logic.Services.Dispatch;

/// <summary>
///     Запись каждого сброса подписи confirmation (AI/wiki/logging.md п. 2, bugs B9): в БД ConfirmedDate (или EmailConfirmationSentDate)
///     есть, в сохраняемом грузе — NULL. Поведение не меняется — только Warning с тем, что нужно для разбора: старая копия App или законное
///     действие (смена ставки, снятие карриера, Delete Confirmation, Undo) </summary>
public static class ConfirmationResetLog {

    /// <summary>
    ///     Копия App считается старше БД, если её LastModifiedDate меньше больше чем на это (App возит дату с переводом в местное время) </summary>
    private static readonly TimeSpan ConfirmationResetTolerance = TimeSpan.FromSeconds(1);

    /// <param name="before">груз в БД до сохранения</param>
    /// <param name="after">сохраняемый груз</param>
    /// <param name="appLastModified">LastModifiedDate пришедшей копии; null — Undo (копии App нет)</param>
    public static void Write(Load before, Load after, DateTime? appLastModified, string method) {
        var signatureReset = before.ConfirmedDate != null && after.ConfirmedDate == null;
        var sentReset = before.EmailConfirmationSentDate != null && after.EmailConfirmationSentDate == null;
        if (signatureReset == false && sentReset == false) return;

        var now = DateTime.UtcNow;
        var changed = new Dictionary<string, string>();
        void Compare<T>(string name, T old, T @new) {
            if (EqualityComparer<T>.Default.Equals(old, @new) == false) {
                changed[name] = $"{old?.ToString() ?? "null"} -> {@new?.ToString() ?? "null"}";
            }
        }
        Compare("LineHaul", before.LineHaul, after.LineHaul);
        Compare("ConfirmationFile", before.ConfirmationFile, after.ConfirmationFile);
        Compare("DatCompanyId", before.DatCompanyId, after.DatCompanyId);
        Compare("Status", ((LoadStatus)before.Status).ToString(), ((LoadStatus)after.Status).ToString());
        Compare("EmailConfirmationSent", before.EmailConfirmationSent, after.EmailConfirmationSent);
        Compare("EmailConfirmationSentDate", before.EmailConfirmationSentDate, after.EmailConfirmationSentDate);
        Compare("ConfirmedDate", before.ConfirmedDate, after.ConfirmedDate);
        Compare("ConfirmedFile", before.ConfirmedFile, after.ConfirmedFile);

        double? appCopyOlderSeconds = appLastModified == null ? null : (before.LastModifiedDate - appLastModified.Value).TotalSeconds;
        var details = new {
            reset = signatureReset ? (sentReset ? "signature, sent date" : "signature") : "sent date",
            signedAt = before.ConfirmedDate,
            sinceSigned = before.ConfirmedDate == null ? null : StringExtension.ToString(now - before.ConfirmedDate.Value),
            sentAt = before.EmailConfirmationSentDate,
            dbLastModified = before.LastModifiedDate,
            appLastModified,
            appCopyOlderSeconds,
            appCopyIsOlder = appCopyOlderSeconds > ConfirmationResetTolerance.TotalSeconds,
            changed
        };
        using (_l.Property(AppSettings.LogDetailsProperty, JsonExtension.Serialize(details))) {
            _l.w($"Confirmation reset: load {before.IndexPrefix}{before.Index}{before.IndexExtra} ({before.EntityId}), {method ?? "server"}");
        }
    }
}
