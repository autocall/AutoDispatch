using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using AutoDispatch.Dtos.Data;
using AutoDispatch.Dtos.Dtos;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Entities.Dispatch;
using AutoDispatch.Web.Logic.Services.Dispatch;
using AutoDispatch.Web.Server.Infrastructure;

namespace AutoDispatch.Web.Test;

[CollectionDefinition("LogCapture", DisableParallelization = true)]
public class LogCaptureCollection { }

/// <summary>
///     Доработка логирования (AI/wiki/logging.md): лента действий сервера (п. 1), сброс подписи confirmation (п. 2, bugs B9),
///     пользователь и сессия в ошибке ExceptionHandler (п. 3, bugs B5). Без БД и сервера: _l перенаправлен в память
///     (статический — поэтому тесты класса не параллельно с остальными) </summary>
[Collection("LogCapture")]
public class ActionLog_Test {

    private class Collector : ILogEventSink {
        public readonly List<LogEvent> Events = new();
        public void Emit(LogEvent logEvent) {
            lock (Events) Events.Add(logEvent);
        }
    }

    private static Collector Capture() {
        var collector = new Collector();
        var logger = new LoggerConfiguration().MinimumLevel.Verbose().Enrich.FromLogContext().WriteTo.Sink(collector).CreateLogger();
        _l.Init(new CommonLogger(logger));
        return collector;
    }

    private static string Text(LogEvent e) => e.RenderMessage();
    private static string Prop(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var value) ? (value as ScalarValue)?.Value?.ToString() : null;

    [Fact]
    public void Test01_DescribeLoad() {
        var userId = Guid.NewGuid();
        var load = new LoadDto { Index = null };
        // новый груз: номер — из ответа сервера, в запросе его ещё нет
        var saved = new LoadDto { EntityId = load.EntityId, Index = 56329 };
        Assert.Equal($"SaveLoad: load 56329 ({load.EntityId}), created",
            DispatchRequestDescriber.Describe("SaveLoad", new SaveLoadRequestData(userId) { Load = load }, new SaveLoadResponseData { Load = saved }));
        // без ответа — «new»
        Assert.Equal($"SaveLoad: load new ({load.EntityId}), created",
            DispatchRequestDescriber.Describe("SaveLoad", new SaveLoadRequestData(userId) { Load = load }, null));
        var existing = new LoadDto { Index = 100 };
        Assert.Equal($"SaveLoad: load 100 ({existing.EntityId}), updated, invoice",
            DispatchRequestDescriber.Describe("SaveLoad", new SaveLoadRequestData(userId) { Load = existing, SaveInvoice = true }, null));
        var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        Assert.Equal($"DeleteLoads: loads 2: {ids[0]}, {ids[1]}",
            DispatchRequestDescriber.Describe("DeleteLoads", new DeleteLoadsRequestData(userId) { LoadIds = ids }, null));
        // тип без описания — только имя метода
        Assert.Equal("ProviderEnabled", DispatchRequestDescriber.Describe("ProviderEnabled", new ProviderEnabledRequestData(userId), null));
    }

    [Fact]
    public async Task Test02_ExceptionHandlerUserAndSession() {
        var collector = Capture();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Email, "user@example.com")], "Test"));
        context.Request.Headers["X-Request-Id"] = "20261208-101500-a1b2c3-17";
        context.Request.Path = "/Api/Dispatch/Helpers/Distance";
        await new ExceptionHandler().TryHandleAsync(context, new InvalidOperationException("boom"), CancellationToken.None);

        var e = collector.Events.Single(x => Text(x).StartsWith("ExceptionHandler: error"));
        Assert.Equal("user@example.com", Prop(e, "UserName"));
        Assert.Equal("20261208-101500-a1b2c3", Prop(e, AppSettings.LogSessionProperty));
        Assert.Equal("/Api/Dispatch/Helpers/Distance", Prop(e, "RequestPath"));
    }

    [Fact]
    public void Test03_ConfirmationReset() {
        var collector = Capture();
        var signed = DateTime.UtcNow.AddMinutes(-2);
        var dbModified = DateTime.UtcNow.AddSeconds(-30);
        Load Db() => new() {
            EntityId = Guid.NewGuid(), Index = 56387, ConfirmedDate = signed, ConfirmedFile = "confirmation_1.pdf",
            EmailConfirmationSentDate = signed.AddMinutes(-5), Status = (byte)LoadStatus.Dispatched, DatCompanyId = Guid.NewGuid(),
            LastModifiedDate = dbModified
        };

        // старая копия App (B9): подпись и дата отправки пусты, копия старше БД на минуту
        var before = Db();
        var after = Db();
        after.EntityId = before.EntityId;
        after.DatCompanyId = before.DatCompanyId;
        after.ConfirmedDate = null;
        after.ConfirmedFile = null;
        after.EmailConfirmationSentDate = null;
        ConfirmationResetLog.Write(before, after, dbModified.AddMinutes(-1), "SaveLoad");
        var e = collector.Events.Single();
        Assert.Equal(LogEventLevel.Warning, e.Level);
        Assert.Equal($"Confirmation reset: load 56387 ({before.EntityId}), SaveLoad", Text(e));
        var details = Prop(e, AppSettings.LogDetailsProperty);
        Assert.Contains("\"reset\":\"signature, sent date\"", details);
        Assert.Contains("\"appCopyIsOlder\":true", details);
        Assert.Contains("onfirmedFile", details); // ключ словаря — camelCase или как есть, смотря по JsonExtension

        // подпись на месте — записи нет; Undo без копии App — метод в тексте, appCopyIsOlder false
        collector.Events.Clear();
        ConfirmationResetLog.Write(Db(), Db(), dbModified, "SaveLoad");
        Assert.Empty(collector.Events);
        var undoAfter = Db();
        undoAfter.ConfirmedDate = null;
        ConfirmationResetLog.Write(Db(), undoAfter, null, null);
        Assert.EndsWith(", server", Text(collector.Events.Single()));
        Assert.Contains("\"appCopyIsOlder\":false", Prop(collector.Events.Single(), AppSettings.LogDetailsProperty));
    }
}
