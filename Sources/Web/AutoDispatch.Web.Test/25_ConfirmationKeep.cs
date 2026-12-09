using Serilog;
using Serilog.Core;
using Serilog.Events;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Entities.Dispatch;
using AutoDispatch.Web.Logic.Services.Dispatch;

namespace AutoDispatch.Web.Test;

/// <summary>
///     B9: копия груза из App, взятая до отправки или подписи confirmation, их не стирает (ConfirmationKeep); законные сбросы — как раньше.
///     Сценарии — из лога 2026-12-08 (AI/wiki/bugs.md B9 «Повтор в бою»). Без БД и сервера: _l перенаправлен в память </summary>
[Collection("LogCapture")]
public class ConfirmationKeep_Test {

    private class Collector : ILogEventSink {
        public readonly List<LogEvent> Events = new();
        public void Emit(LogEvent logEvent) {
            lock (Events) Events.Add(logEvent);
        }
    }

    private static Collector Capture() {
        var collector = new Collector();
        _l.Init(new CommonLogger(new LoggerConfiguration().MinimumLevel.Verbose().Enrich.FromLogContext().WriteTo.Sink(collector).CreateLogger()));
        return collector;
    }

    private static readonly DateTime Sent = new(2026, 12, 8, 18, 49, 46, 177, DateTimeKind.Utc);
    private static readonly DateTime Signed = new(2026, 12, 8, 18, 50, 12, DateTimeKind.Utc);
    private static readonly DateTime DbModified = new(2026, 12, 8, 18, 50, 13, 792, DateTimeKind.Utc);
    private static readonly Guid Carrier = Guid.NewGuid();
    private static readonly Guid LoadId = Guid.NewGuid();

    /// <summary> Груз 56434 в БД: отправлен и подписан </summary>
    private static Load Db() => new() {
        EntityId = LoadId, Index = 56434, DatCompanyId = Carrier, Status = (byte)LoadStatus.Assigned, LineHaul = 1950,
        ConfirmationFile = "confirmation_js_freight_llc_OGSR_tmp.pdf", ConfirmationDate = Sent.AddSeconds(-5),
        EmailConfirmationSent = "[\"carrier@example.com\"]", EmailConfirmationSentDate = Sent,
        ConfirmedDate = Signed, ConfirmedFile = "confirmation_js_freight_llc_ogsr.pdf", LastModifiedDate = DbModified
    };

    /// <summary> Копия App: то же, без подписи, с датой изменения копии </summary>
    private static Load Copy(DateTime lastModified) {
        var load = Db();
        load.ConfirmedDate = null;
        load.ConfirmedFile = null;
        load.LastModifiedDate = lastModified;
        return load;
    }

    /// <summary> 56434: карточка открыта после отправки, до подписи, в ней правили заметку — подпись остаётся, правка сохраняется </summary>
    [Fact]
    public void Test01_CardOpenedBeforeSignature() {
        var collector = Capture();
        var before = Db();
        var after = Copy(Sent.AddMilliseconds(26));
        after.Comments = "edited in the card";
        Assert.True(ConfirmationKeep.Apply(before, after, after.LastModifiedDate, "SaveLoads"));
        Assert.Equal(Signed, after.ConfirmedDate);
        Assert.Equal(before.ConfirmedFile, after.ConfirmedFile);
        Assert.Equal("edited in the card", after.Comments);
        var e = collector.Events.Single();
        Assert.Equal(LogEventLevel.Warning, e.Level);
        Assert.Equal($"Confirmation kept: load 56434 ({LoadId}), SaveLoads", e.RenderMessage());
        Assert.Contains("signature", ((ScalarValue)e.Properties[AppSettings.LogDetailsProperty]).Value!.ToString());

        // сброса после возврата нет
        collector.Events.Clear();
        ConfirmationResetLog.Write(before, after, after.LastModifiedDate, "SaveLoads");
        Assert.Empty(collector.Events);
    }

    /// <summary> 56352/56358/56379: карточка открыта до создания confirmation — в копии нет ни файла, ни отправки, ни подписи; правка ставки в карточке сохраняется </summary>
    [Fact]
    public void Test02_CardOpenedBeforeConfirmation() {
        Capture();
        var after = Copy(Sent.AddMinutes(-10));
        after.ConfirmationFile = null;
        after.ConfirmationDate = null;
        after.EmailConfirmationSent = null;
        after.EmailConfirmationSentDate = null;
        after.LineHaul = 2000;
        Assert.True(ConfirmationKeep.Apply(Db(), after, after.LastModifiedDate, "SaveLoads"));
        var db = Db();
        Assert.Equal(db.ConfirmationFile, after.ConfirmationFile);
        Assert.Equal(db.EmailConfirmationSent, after.EmailConfirmationSent);
        Assert.Equal(Sent, after.EmailConfirmationSentDate);
        Assert.Equal(Signed, after.ConfirmedDate);
        Assert.Equal(2000, after.LineHaul);
    }

    /// <summary> Законные сбросы 2026-12-08 — копия не старше подписи или действие над confirmation/карриером: ничего не возвращается </summary>
    [Fact]
    public void Test03_LegitimateResetsUntouched() {
        var collector = Capture();
        // снятие карриера (56417, 21787, 56420): копия свежая, карриер и файл пусты
        var unassign = Copy(DbModified);
        unassign.DatCompanyId = null;
        unassign.ConfirmationFile = null;
        unassign.EmailConfirmationSentDate = null;
        Assert.False(ConfirmationKeep.Apply(Db(), unassign, unassign.LastModifiedDate, "SaveLoads"));
        // снятие карриера даже со старой копией — действие пользователя
        var staleUnassign = Copy(Sent.AddMinutes(-10));
        staleUnassign.DatCompanyId = null;
        Assert.False(ConfirmationKeep.Apply(Db(), staleUnassign, staleUnassign.LastModifiedDate, "SaveLoads"));
        // окно Line Haul (21782): свежая копия, всё очищено
        var lineHaul = Copy(DbModified);
        lineHaul.LineHaul = 2000;
        lineHaul.ConfirmationFile = null;
        lineHaul.EmailConfirmationSent = null;
        lineHaul.EmailConfirmationSentDate = null;
        Assert.False(ConfirmationKeep.Apply(Db(), lineHaul, lineHaul.LastModifiedDate, "SaveLoad"));
        // повторная отправка (56418, 56408, 56433): свежая копия без даты отправки
        var resend = Copy(DbModified);
        resend.ConfirmedDate = Signed;
        resend.ConfirmedFile = Db().ConfirmedFile;
        resend.EmailConfirmationSentDate = null;
        Assert.False(ConfirmationKeep.Apply(Db(), resend, resend.LastModifiedDate, "SaveLoad"));
        // Undo — копии App нет
        Assert.False(ConfirmationKeep.Apply(Db(), Copy(Sent), null, "UndoApply"));
        Assert.Empty(collector.Events);
    }

    /// <summary> Карточка открыта после отправки, до подписи: файл confirmation удалили или заменили в ней — подпись не возвращается </summary>
    [Fact]
    public void Test04_ConfirmationFileChangedInCard() {
        Capture();
        var deleted = Copy(Sent.AddSeconds(5));
        deleted.ConfirmationFile = null;
        deleted.ConfirmationDate = null;
        Assert.False(ConfirmationKeep.Apply(Db(), deleted, deleted.LastModifiedDate, "SaveLoads"));
        Assert.Null(deleted.ConfirmationFile);
        Assert.Null(deleted.ConfirmedDate);

        var replaced = Copy(Sent.AddSeconds(5));
        replaced.ConfirmationFile = "confirmation_new.pdf";
        Assert.False(ConfirmationKeep.Apply(Db(), replaced, replaced.LastModifiedDate, "SaveLoads"));
        Assert.Null(replaced.ConfirmedDate);
    }
}
