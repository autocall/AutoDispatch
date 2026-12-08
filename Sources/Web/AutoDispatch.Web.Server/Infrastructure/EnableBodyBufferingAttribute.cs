using Microsoft.AspNetCore.Mvc.Filters;

namespace AutoDispatch.Web.Server.Infrastructure;

/// <summary>
///     Тело запроса можно перечитать после привязки модели (Request.Body.Position = 0): resource filter срабатывает до model binding.
///     Нужно, чтобы записать в лог сырое тело запроса, которое модель не разобрала (webhook CarrierView, AI/wiki/logging.md п. 4.4) </summary>
public class EnableBodyBufferingAttribute : Attribute, IResourceFilter {
    public void OnResourceExecuting(ResourceExecutingContext context) {
        context.HttpContext.Request.EnableBuffering();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) {
    }
}
