using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Logic;
using AutoDispatch.Web.Logic.Services.Dispatch;
using AutoDispatch.Web.Logic.WebServices.CarrierView;
using AutoDispatch.Web.Server.Infrastructure;

namespace AutoDispatch.Web.Server.Controllers;

/// <summary>
///     Webhook CarrierView (V1 DispatchController.UpdateLocation): тот же путь /Dispatch/UpdateLocation — при переезде в настройках
///     CarrierView меняется только домен. Без логина, как в V1; ответ как в V1 — 200 {Success[, Error]} (AI/wiki/app-testing.md 6.14) </summary>
[AllowAnonymous]
public class CarrierViewController : BaseController {

    private DispatchService DispatchService => Host.GetService<DispatchService>();

    public CarrierViewController(ServicesHost host) : base(host) { }

    [HttpPost("~/Dispatch/UpdateLocation"), EnableBodyBuffering]
    public async Task<ActionResult> UpdateLocation([FromBody] CarrierViewUpdateLocationRequest model) {
        if (model?.load == null) {
            // без груза (bugs B4): вместо NullReferenceException — сырое тело, по нему виден тип события; ответ — как при ошибке
            using (_l.Property(AppSettings.LogDetailsProperty, await ReadRawBodyAsync())) {
                _l.w("UpdateLocation: request without load");
            }
            return JsonSuccess(new { Success = false, Error = "Request without load" });
        }
        try {
            await DispatchService.CarrierViewUpdateLocationAsync(model);
            return JsonSuccess(new { Success = true });
        } catch (Exception e) {
            // в Details — исключение и тело webhook: исключение записи Details перекрыло бы (DetailsEnricher), поэтому оно здесь текстом
            using (_l.Property(AppSettings.LogDetailsProperty, ExceptionFormatter.Format(e) + "\n\n" + await ReadRawBodyAsync())) {
                _l.e($"UpdateLocation: {e.GetType().Name}: {e.Message}");
            }
            return JsonSuccess(new { Success = false, Error = e.Message });
        }
    }

    private async Task<string> ReadRawBodyAsync() {
        Request.Body.Position = 0;
        using var reader = new StreamReader(Request.Body, leaveOpen: true);
        return (await reader.ReadToEndAsync()).Truncate(AppSettings.ClientLogDetailsMaxLength);
    }
}
