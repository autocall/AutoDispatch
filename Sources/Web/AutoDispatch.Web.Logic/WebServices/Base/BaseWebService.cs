using System.Net;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Logic.Services;

namespace AutoDispatch.Web.Logic.WebServices;

/// <summary>
///     Внешние HTTP API (DAT, Truckstop, PBX): исключения ловятся внутри и превращаются в ApiResult.Failed </summary>
public abstract class BaseWebService : IService {

    /// <summary>
    ///     Debug: локальная БД — копия боевой с настоящими телефонами складов и водителей и токенами CarrierView клиентов, поэтому то,
    ///     что дошло бы до людей или аккаунтов клиентов (SMS, запись в CarrierView), не отправляется — в лог пишется, что не отправлено.
    ///     Письма в Debug уходят только на AppSettings.DebugEmailRecipient (аудит D8). true — не отправлять </summary>
    protected static bool IsBlockedInDebug(string what) {
#if DEBUG
        _l.w($"Debug: not sent — {what}");
        return true;
#else
        return false;
#endif
    }
}

public sealed class ApiResult<T> {

    public bool Success { get; private set; }
    public T Data { get; private set; }
    public string ErrorMessage { get; private set; }
    public HttpStatusCode StatusCode { get; private set; }

    public static ApiResult<T> Successed(T data) {
        return new ApiResult<T> { Success = true, Data = data, StatusCode = HttpStatusCode.OK };
    }

    public static ApiResult<T> Failed(HttpStatusCode statusCode, string error) {
        return new ApiResult<T> { Success = false, Data = default, StatusCode = statusCode, ErrorMessage = error };
    }

    public static ApiResult<T> Failed(Exception e) {
        return Failed(HttpStatusCode.InternalServerError, e.Message);
    }
}
