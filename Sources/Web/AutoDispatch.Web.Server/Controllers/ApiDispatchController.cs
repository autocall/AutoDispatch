using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using AutoDispatch.Dtos.Data;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Dtos.Requests;
using AutoDispatch.Dtos.Responses;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Exceptions;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Data.Enums;
using AutoDispatch.Web.Logic;
using AutoDispatch.Web.Logic.Monitoring;
using AutoDispatch.Web.Logic.Services.Dispatch;

namespace AutoDispatch.Web.Server.Controllers;

/// <summary>
///     Канал App (V1 DispatchApiController, протокол — AI/wiki/protocol.md): один POST Request на все методы IDispatchService
///     по EventRequest.Name, Response — long-polling событий компании (варианты *Zip с gzip App не вызывал — удалены). Тело — JSON с $type (DispatchJson),
///     читается из потока: V1-клиент шлёт его с Content-Type x-www-form-urlencoded. Ответ всегда 200 с EventResponse,
///     ошибка — Status Failed + ErrorMessage, как в V1. UserId в Data сверяется с токеном; статус пользователя (IsDeleted)
///     проверяется на каждом запросе в ApiBaseController — удалённому 401, а не 200 с Failed. Request работает только с записями
///     компании пользователя (ServicesHost.DispatchCompanyId, аудит D1) </summary>
[Route("Api/Dispatch/[action]")]
public class ApiDispatchController : ApiBaseController {

    private const string JsonContentType = "application/json";

    private readonly DispatchPollRegistry _polls;
    private readonly MetricCollector _metrics;

    private DispatchService Service => Host.GetService<DispatchService>();

    public ApiDispatchController(ServicesHost host, DispatchPollRegistry polls, MetricCollector metrics) : base(host) {
        this._polls = polls;
        this._metrics = metrics;
    }

    [HttpPost, DisableRequestSizeLimit]
    public async Task<ActionResult> Request() {
        var wrapper = DispatchJson.Deserialize<EventRequest>(await ReadBodyAsync());
        var response = await InvokeAsync(wrapper);
        return Content(DispatchJson.Serialize(response), JsonContentType);
    }

    /// <summary>
    ///     Long-polling: ждёт события компании новее Data.EventId (DispatchService.EventNotificationAsync) </summary>
    [HttpPost]
    public async Task<ActionResult> Response() {
        var wrapper = DispatchJson.Deserialize<EventRequest>(await ReadBodyAsync());
        var response = await WaitEventsAsync(wrapper);
        return Content(DispatchJson.Serialize(response), JsonContentType);
    }

    #region [ private ]

    /// <summary>
    ///     Метрики: время и исход каждого запроса (ошибка — кроме InfoException); дольше DispatchSlowRequest — warning с именем метода;
    ///     успешный изменяющий запрос — пользователь в ActiveUsers и запуск App в ActiveSessions, запись Information с объектом запроса </summary>
    private async Task<EventResponse> InvokeAsync(EventRequest wrapper) {
        var stopwatch = Stopwatch.StartNew();
        var failed = false;
        try {
            var userId = GetUserId();
            if (wrapper?.Data == null || wrapper.Data.UserId != userId) {
                throw new AccessDeniedException();
            }
            if (DispatchRequestHandlers.All.TryGetValue(wrapper.Name ?? "", out var handler) == false) {
                throw new InfoException($"Unknown request: {wrapper.Name}");
            }
            if (handler.RequestType.IsInstanceOfType(wrapper.Data) == false) {
                throw new InfoException($"Request {wrapper.Name} expects {handler.RequestType.Name}");
            }
            if (handler.HasAccess(GetRoles()) == false) {
                throw new AccessDeniedException();
            }
            Host.DispatchCompanyId = await Service.GetCompanyIdByUserIdAsync(userId);
            Host.DispatchRequestName = handler.Name;
            var data = await handler.Invoke(Service, wrapper.Data);
            if (handler.IsChange) {
                _metrics.AddUserSession(MetricTypeEnum.ActiveUsers, MetricTypeEnum.ActiveSessions, userId, GetAppSession());
                // лента действий пользователя (AI/wiki/logging.md п. 1): UserName и Session — колонки записи из контекста запроса
                _l.i(DispatchRequestDescriber.Describe(handler.Name, wrapper.Data, data));
            }
            return new EventResponse { Status = ResponseStatus.Success, Data = data };
        } catch (Exception e) {
            e = e.GetBaseException();
            if (e is InfoException == false) {
                failed = true;
                _l.e($"Request {wrapper?.Name}: UserId {wrapper?.Data?.UserId}", e);
            }
            return new EventResponse { Status = ResponseStatus.Failed, ErrorMessage = e.Message };
        } finally {
            var elapsed = stopwatch.Elapsed;
            _metrics.AddCall(MetricTypeEnum.DispatchRequestLatency, elapsed,
                failed ? MetricTypeEnum.DispatchRequestErrorCounter : MetricTypeEnum.DispatchRequestCounter);
            if (elapsed > AppSettings.DispatchSlowRequest) {
                _metrics.Add(MetricTypeEnum.DispatchRequestSlowCounter, 1);
                _l.w($"Slow request {wrapper?.Name}: {elapsed.TotalSeconds:F1} s");
            }
        }
    }

    private async Task<EventResponse> WaitEventsAsync(EventRequest wrapper) {
        var userId = GetUserId();
        var session = GetAppSession();
        int lastEventId = 0;
        var cts = _polls.Begin(userId, session, HttpContext.RequestAborted);
        try {
            if (wrapper?.Data is EventNotificationRequestData data == false || data.UserId != userId) {
                throw new AccessDeniedException();
            }
            lastEventId = data.EventId ?? 0;
            var responseData = await Service.EventNotificationAsync(data, cts);
            lastEventId = responseData.Events.Any() ? responseData.Events.Max(r => r.EventId) : lastEventId;
            return new EventResponse { Status = ResponseStatus.Success, Data = responseData, EventId = lastEventId };
        } catch (Exception e) {
            // отмена новым запросом того же запуска App — штатно, как в V1 (Failed без записи в лог)
            if (e is OperationCanceledException == false) {
                _l.e($"Response: UserId {userId}", e);
            }
            return new EventResponse { Status = ResponseStatus.Failed, ErrorMessage = e.GetBaseException().Message, EventId = lastEventId };
        } finally {
            _polls.End(userId, session, cts);
        }
    }

    private List<RoleEnum> GetRoles() {
        return base.User.FindAll(System.Security.Claims.ClaimTypes.Role)
            .Select(c => Enum.TryParse<RoleEnum>(c.Value, out var role) ? role : RoleEnum.Unknown)
            .Where(r => r != RoleEnum.Unknown)
            .ToList();
    }

    private async Task<string> ReadBodyAsync() {
        using var reader = new StreamReader(base.Request.Body);
        return await reader.ReadToEndAsync();
    }

    #endregion [ private ]
}
