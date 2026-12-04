using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using AutoDispatch.Web.Common;
using AutoDispatch.Web.Data.Enums;
using AutoDispatch.Web.Logic.Monitoring;
using AutoDispatch.Web.Common.Extensions;

namespace AutoDispatch.Web.Logic.WebServices;

/// <summary>
///     SMS через Bandwidth (V1 SmsDataService.SendBrandwidthSmsAsync без картинок — они были нужны только чату).
///     Voxbone в V1 помечен как не работающий и не переносится </summary>
public class SmsWebService : BaseWebService {

    private static readonly HttpClient Http = new HttpClient { Timeout = AppSettings.ExternalTimeout };

    private readonly MetricCollector _metrics;

    public SmsWebService(ServicesHost host) {
        this._metrics = host.ServiceProvider.GetRequiredService<MetricCollector>();
    }

    public async Task<ApiResult<string>> SendSmsAsync(string fromPhone, string toPhone, string message) {
        if (IsBlockedInDebug($"SMS from {fromPhone} to {toPhone}: {message}")) {
            return ApiResult<string>.Failed(System.Net.HttpStatusCode.ServiceUnavailable, $"Debug: SMS to {toPhone} is not sent");
        }
        if (AppSettings.BandwidthUrl == null || AppSettings.BandwidthClientId == null) {
            _l.w($"SMS to {toPhone} is not sent: Bandwidth is not configured");
            return ApiResult<string>.Failed(System.Net.HttpStatusCode.ServiceUnavailable, "Bandwidth is not configured");
        }
        var stopwatch = Stopwatch.StartNew();
        var result = await SendCoreAsync(fromPhone, toPhone, message);
        _metrics.AddExternal(MetricTypeEnum.SmsLatency, stopwatch.Elapsed, result.Success);
        return result;
    }

    private static async Task<ApiResult<string>> SendCoreAsync(string fromPhone, string toPhone, string message) {
        try {
            using var request = new HttpRequestMessage(HttpMethod.Post, AppSettings.BandwidthUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync());
            var data = DispatchJson.Serialize(new {
                from = DispatchStringExtension.ToLocalPhone(fromPhone),
                to = DispatchStringExtension.ToLocalPhone(toPhone),
                applicationId = AppSettings.BandwidthApplicationId,
                text = message,
                media = new string[0]
            }, TypeNameHandling.None);
            request.Content = new StringContent(data, Encoding.UTF8, "application/json");
            using var response = await Http.SendAsync(request);
            var json = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode == false) {
                _l.e($"Bandwidth [{(int)response.StatusCode}] to {toPhone}: {json.Truncate(500)}");
                return ApiResult<string>.Failed(response.StatusCode, json.Truncate(200));
            }
            // ответ Bandwidth (V1 писал его в текст) — в Details
            using (_l.Property(AppSettings.LogDetailsProperty, json)) {
                _l.i($"SMS sent to {toPhone}");
            }
            return ApiResult<string>.Successed(json);
        } catch (Exception e) {
            _l.e($"Bandwidth to {toPhone} failed", e);
            return ApiResult<string>.Failed(e);
        }
    }

    private const string TokenUrl = "https://api.bandwidth.com/api/v1/oauth2/token";
    // токен живёт час и общий на процесс; два одновременных запроса токена безвредны
    private static string _token;
    private static DateTime _tokenExpires;

    private static async Task<string> GetTokenAsync() {
        if (DateTime.UtcNow < _tokenExpires) {
            return _token;
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{AppSettings.BandwidthClientId}:{AppSettings.BandwidthClientSecret}")));
        request.Content = new StringContent("grant_type=client_credentials", Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await Http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        if (response.IsSuccessStatusCode == false) {
            throw new InvalidOperationException($"Bandwidth token [{(int)response.StatusCode}]: {json.Truncate(200)}");
        }
        var token = JObject.Parse(json);
        _token = token.Value<string>("access_token");
        // минута запаса до истечения
        _tokenExpires = DateTime.UtcNow.AddSeconds(token.Value<int>("expires_in") - 60);
        return _token;
    }
}
