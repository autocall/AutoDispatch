using System.Net;
using Microsoft.AspNetCore.Diagnostics;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Exceptions;
using AutoDispatch.Web.Common.Extensions;

namespace AutoDispatch.Web.Server.Infrastructure;

/// <summary>
///     InfoException → 400 { error } с текстом, не логируется; AccessDeniedException → 403 «Access denied»;
///     остальные → 500 { error: "Server error {номер}" }: текст исключения — только в лог с тем же номером
///     (поиск Text на /Admin/Logs), наружу не уходит — в том числе анонимам публичных страниц ([[audit]] D11) </summary>
public class ExceptionHandler : IExceptionHandler {
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken) {
        var e = exception.GetBaseException();
        var number = Guid.NewGuid().ToString("N")[..8];
        if (e is InfoException == false) {
            _l.e($"ExceptionHandler: error {number}", exception);
        }
        var (status, error) = e switch {
            InfoException => (HttpStatusCode.BadRequest, e.Message),
            AccessDeniedException => (HttpStatusCode.Forbidden, e.Message),
            _ => (HttpStatusCode.InternalServerError, $"Server error {number}")
        };
        httpContext.Response.StatusCode = (int)status;
        httpContext.Response.ContentType = "application/json";
        var result = JsonExtension.Serialize(new { error });
        await httpContext.Response.WriteAsync(result, cancellationToken);
        return true;
    }
}
