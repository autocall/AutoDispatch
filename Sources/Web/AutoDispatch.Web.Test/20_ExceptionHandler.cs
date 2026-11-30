using System.Net;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;
using AutoDispatch.Web.Common.Exceptions;
using AutoDispatch.Web.Server.Infrastructure;

namespace AutoDispatch.Web.Test;

/// <summary>
///     ExceptionHandler ([[audit]] D11): текст наружу — только у InfoException и AccessDeniedException, остальное — «Server error {номер}» </summary>
public class ExceptionHandler_Test {

    private static async Task<(HttpStatusCode Status, string Error)> HandleAsync(Exception exception) {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        Assert.True(await new ExceptionHandler().TryHandleAsync(context, exception, CancellationToken.None));
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        return ((HttpStatusCode)context.Response.StatusCode, (string)JObject.Parse(body)["error"]);
    }

    [Fact]
    public async Task Test01_Info() {
        var (status, error) = await HandleAsync(new InfoException("Max pages: 5. Current pages: 7"));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("Max pages: 5. Current pages: 7", error);
    }

    [Fact]
    public async Task Test02_AccessDenied() {
        var (status, error) = await HandleAsync(new AccessDeniedException());
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("Access denied", error);
    }

    [Fact]
    public async Task Test03_OtherHidden() {
        // текст исключения (SQL, пути) не уходит, в том числе обёрнутый в AggregateException
        var (status, error) = await HandleAsync(new AggregateException(new InvalidOperationException("Invalid column name 'Secret' in /files/x")));
        Assert.Equal(HttpStatusCode.InternalServerError, status);
        Assert.Matches("^Server error [0-9a-f]{8}$", error);
    }

    [Fact]
    public async Task Test04_WrappedInfo() {
        var (status, error) = await HandleAsync(new AggregateException(new InfoException("document was not recognized [1]")));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("document was not recognized [1]", error);
    }
}
