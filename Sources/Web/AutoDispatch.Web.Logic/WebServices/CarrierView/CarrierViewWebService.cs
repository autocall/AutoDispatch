using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Data.Enums;
using AutoDispatch.Web.Logic.Monitoring;

namespace AutoDispatch.Web.Logic.WebServices.CarrierView;

/// <summary>
///     Трекинг водителей carrierview.com/api/loads (V1 DataServices/CarrierView): токен — DispatchCompany.CarrierViewToken </summary>
public class CarrierViewWebService : BaseWebService {

    private static readonly HttpClient Http = new HttpClient {
        BaseAddress = new Uri(AppSettings.CarrierViewUrl),
        Timeout = AppSettings.ExternalTimeout
    };

    private readonly MetricCollector _metrics;

    /// <summary>
    ///     Scope записей обмена с CarrierView — тег «CarrierView» на /Admin/Logs: запросы, ответы, ошибки, Sync. Webhook — без него </summary>
    public const string LogScope = "carrierview";

    public CarrierViewWebService(ServicesHost host) {
        this._metrics = host.ServiceProvider.GetRequiredService<MetricCollector>();
    }

    // {"success":false,"error_code":"required_fields_errors","errors":["Driver phone: Only US numbers available"]}
    // {"success":false,"error_code":"required_fields_errors","errors":{"driver_phone":["The driver phone field is required."]}}
    // {"success":false,"error_code":"creation_error","errors":{"code":"landline"}} - received unexpected format
    public Task<ApiResult<Response>> CreateLoadAsync(string token, CreateLoadRequest requestData) {
        return SendAsync<Response>(token, HttpMethod.Post, "/api/loads", requestData, $"CreateLoad: load {requestData.load_id}");
    }

    public Task<ApiResult<Response>> EditLoadAsync(string token, int id, EditRequest requestData) {
        return SendAsync<Response>(token, HttpMethod.Patch, $"/api/loads/{id}", requestData, $"EditLoad: tracker {id}");
    }

    public Task<ApiResult<Response>> GetLoadAsync(string token, int id) {
        return SendAsync<Response>(token, HttpMethod.Get, $"/api/loads/{id}", null);
    }

    // {"success":true,"data":{"position":{"driver_phone":"+15705735390","type":"stopped","rotation":"-171.9494382413","address":"Westfield, OH","latitude":"41.0291409","longitude":"-81.9084239","late_secs":0,"stopped_duration":16347,"drive_duration":null,"paused_duration":null}}}
    public Task<ApiResult<Response2>> GetPositionAsync(string token, int id) {
        return SendAsync<Response2>(token, HttpMethod.Get, $"/api/loads/{id}/last-position", null);
    }

    /// <summary>
    ///     DETACH + DISABLE </summary>
    public Task<ApiResult<Response>> DeleteLoadAsync(string token, DeleteLoadRequest requestData) {
        return SendAsync<Response>(token, HttpMethod.Patch, $"/api/loads/{requestData.Id}/disable", null, $"DisableLoad: tracker {requestData.Id}");
    }

    /// <summary>
    ///     Строка лога ответа на создание, изменение или выключение трекера: OK или отказ с error_code и errors; полный ответ — в Details </summary>
    public static string DescribeResponse(string what, BaseResponse response) {
        if (response.success) {
            return $"CarrierView {what} — OK";
        }
        var errors = response.errors == null ? "" : String.Join("; ", response.errors.Select(e => $"{e.Key}: {String.Join(". ", e.Value)}"));
        return $"CarrierView {what} — rejected ({response.error_code}): {errors}";
    }

    /// <summary>
    ///     what — для создания, изменения и выключения трекера: запрос и ответ пишутся в лог (отказ — Error, B24); чтение (null) пишет Sync </summary>
    private async Task<ApiResult<T>> SendAsync<T>(string token, HttpMethod method, string url, object body, string what = null)
        where T : BaseResponse {
        using (_l.Scope(LogScope)) {
            if (what != null) {
                // тело запроса (V1 писал его в текст) — в Details: сообщение остаётся коротким
                using (body == null ? null : _l.Property(AppSettings.LogDetailsProperty, DispatchJson.Serialize(body, TypeNameHandling.None))) {
                    _l.i($"CarrierView {what}");
                }
            }
            // создание трекера — SMS водителю от CarrierView; изменение и отключение — чужой аккаунт CarrierView. Чтение позиций в Debug идёт
            if (method != HttpMethod.Get && IsBlockedInDebug($"CarrierView {method} {url}")) {
                return ApiResult<T>.Failed(System.Net.HttpStatusCode.ServiceUnavailable, $"Debug: CarrierView {method} {url} is not sent");
            }
            var stopwatch = Stopwatch.StartNew();
            var result = await SendCoreAsync<T>(token, method, url, body, what);
            _metrics.AddExternal(MetricTypeEnum.CarrierViewLatency, stopwatch.Elapsed, result.Success);
            return result;
        }
    }

    private static async Task<ApiResult<T>> SendCoreAsync<T>(string token, HttpMethod method, string url, object body, string what)
        where T : BaseResponse {
        try {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) {
                request.Content = new StringContent(DispatchJson.Serialize(body, TypeNameHandling.None), Encoding.UTF8, "application/json");
            }
            using var response = await Http.SendAsync(request);
            var json = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode == false) {
                _l.e($"CarrierView [{(int)response.StatusCode}] {method} {url}: {json.Truncate(500)}");
                return ApiResult<T>.Failed(response.StatusCode, json.Truncate(500));
            }
            try {
                var data = DispatchJson.Deserialize<T>(json);
                // отказ приходит с HTTP 200 и success: false — иначе он виден только как UI error в App, без error_code и ответа
                if (what != null) {
                    using (_l.Property(AppSettings.LogDetailsProperty, json)) {
                        if (data.success) {
                            _l.i(DescribeResponse(what, data));
                        } else {
                            _l.e(DescribeResponse(what, data));
                        }
                    }
                }
                return ApiResult<T>.Successed(data);
            } catch (Exception e) {
                _l.e($"CarrierView {method} {url}: {json.Truncate(500)}", e);
                return ApiResult<T>.Failed(e);
            }
        } catch (Exception e) {
            _l.e($"CarrierView {method} {url} failed", e);
            return ApiResult<T>.Failed(e);
        }
    }
}

#region [ models (имена полей — как в JSON carrierview.com) ]

/// <summary>
///     Тело webhook CarrierView → POST /Dispatch/UpdateLocation (V1 CarrierViewUpdateLocationModel) </summary>
public class CarrierViewUpdateLocationRequest {
    public DataResponse load { get; set; }
    public PositionResponse position { get; set; }
}

/// <summary>
///     Общее у ответов carrierview.com: успех, код и тексты отказа </summary>
public abstract class BaseResponse {
    public bool success { get; set; }
    public string error_code { get; set; }
    public IDictionary<string, string[]> errors { get; set; }
}

public class Response : BaseResponse {
    public DataResponse data { get; set; }
}

public class Response2 : BaseResponse {
    public DataResponse2 data { get; set; }
}

public class DataResponse2 {
    public PositionResponse position { get; set; }
}

public class DataResponse {
    public int id { get; set; }
    public string tracking_number_url { get; set; }
    public string client_url { get; set; }
    public string driver_phone { get; set; }
    public string load_id { get; set; }
    public string mc_number { get; set; }
    public bool route_started { get; set; }
    public Track_DriverResponse track_driver { get; set; }
    public bool driver_is_late { get; set; }
    public object time_left_sec { get; set; }
    public object distance_left_meters { get; set; }
    public bool delivery_arrived { get; set; }
    public bool delivery_departed { get; set; }
    public string[] emails { get; set; }
    public string time_filter { get; set; }
    public string[] statuses { get; set; }
    public LocationResponse[] locations { get; set; }
}

public class Track_DriverResponse {
    public string phone { get; set; }
    public string app_status { get; set; }
    public long last_request_time_utc { get; set; }
}

public class LocationResponse {
    public int id { get; set; }
    public string address { get; set; }
    public CoordsResponse coords { get; set; }
    public string timezone { get; set; }
    public string dateFrom { get; set; }
    public string dateTo { get; set; }
    public string type { get; set; }
    public string company { get; set; }
    public string comment { get; set; }
    public DateTime? arrived_utc { get; set; }
    public string arrived { get; set; }
    public DateTime? departed_utc { get; set; }
    public string departed { get; set; }
}

public class CoordsResponse {
    public string lat { get; set; }
    public string lng { get; set; }
}

public class PositionResponse {
    public string driver_phone { get; set; }
    public string type { get; set; }
    public float? rotation { get; set; } // null у позиции из браузера (bugs B22)
    public string address { get; set; }
    public float latitude { get; set; }
    public float longitude { get; set; }
    public object late_secs { get; set; }
    public object stopped_duration { get; set; }
    public int? drive_duration { get; set; }
    public object paused_duration { get; set; }
}

public class EditRequest {
    public string mc_number { get; set; }
    public List<EditLocationRequest> locations { get; set; }
}

public class EditLocationRequest {
    public int id { get; set; }
    public string comment { get; set; }
}

public class CreateLoadRequest {
    public string driver_phone { get; set; }
    public string location_type { get; set; }
    public string mc_number { get; set; }
    public string load_id { get; set; }
    public string[] emails { get; set; }
    public CreateLocationRequest[] locations { get; set; }
}

public class CreateLocationRequest {
    public string address { get; set; }
    public string company { get; set; }
    public string comment { get; set; }
    public string type { get; set; }
    public string dateFrom { get; set; }
    public string dateTo { get; set; }
}

public class DeleteLoadRequest {
    public int Id { get; set; }
}

#endregion [ models (имена полей — как в JSON carrierview.com) ]
