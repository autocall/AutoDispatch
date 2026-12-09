using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Data.Entities.Dispatch;

namespace AutoDispatch.Web.Logic.Services.Dispatch;

/// <summary>
///     B9 (AI/wiki/bugs.md): копия груза из App, взятая до отправки или подписи confirmation (карточка груза открыта раньше), не стирает
///     то, что сервер записал после неё: файл confirmation, отправку, подпись карриера. Пользователь не мог намеренно убрать то, чего не видел.
///     Остальные правки из карточки сохраняются как есть. Не возвращается, если в карточке сменили карриера, заменили или удалили уже
///     виденный файл confirmation — это действие пользователя, подпись сбрасывается (ConfirmationResetLog). Отступление от V1 </summary>
public static class ConfirmationKeep {

    /// <param name="before">груз в БД до сохранения</param>
    /// <param name="after">сохраняемый груз — поля возвращаются в него</param>
    /// <param name="appLastModified">LastModifiedDate пришедшей копии; null — Undo (копии App нет)</param>
    /// <returns>true — что-то возвращено из БД</returns>
    public static bool Apply(Load before, Load after, DateTime? appLastModified, string method) {
        if (appLastModified == null || before.DatCompanyId != after.DatCompanyId) {
            return false;
        }
        // все три даты ставит сервер: отправку — ConfirmationSend, подпись — ConfirmedSend
        bool OlderThan(DateTime? serverDate) => serverDate != null && appLastModified < serverDate;

        var kept = new List<string>();
        if (after.ConfirmationFile == null && before.ConfirmationFile != null && OlderThan(before.EmailConfirmationSentDate)) {
            // копия старше отправки: confirmation создан и отправлен уже после неё
            after.ConfirmationFile = before.ConfirmationFile;
            after.ConfirmationDate = before.ConfirmationDate;
            kept.Add("confirmation file");
        }
        if (after.ConfirmationFile == before.ConfirmationFile) {
            if (after.EmailConfirmationSentDate == null && OlderThan(before.EmailConfirmationSentDate)) {
                after.EmailConfirmationSent = before.EmailConfirmationSent;
                after.EmailConfirmationSentDate = before.EmailConfirmationSentDate;
                kept.Add("sent date");
            }
            if (after.ConfirmedDate == null && OlderThan(before.ConfirmedDate)) {
                after.ConfirmedDate = before.ConfirmedDate;
                after.ConfirmedFile = before.ConfirmedFile;
                kept.Add("signature");
            }
        }
        if (kept.Count == 0) {
            return false;
        }
        var details = new {
            kept = String.Join(", ", kept),
            signedAt = before.ConfirmedDate,
            sentAt = before.EmailConfirmationSentDate,
            dbLastModified = before.LastModifiedDate,
            appLastModified,
            appCopyOlderSeconds = (before.LastModifiedDate - appLastModified.Value).TotalSeconds
        };
        using (_l.Property(AppSettings.LogDetailsProperty, JsonExtension.Serialize(details))) {
            _l.w($"Confirmation kept: load {before.IndexPrefix}{before.Index}{before.IndexExtra} ({before.EntityId}), {method ?? "server"}");
        }
        return true;
    }
}
