using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoCall.Common.Extensions;
using AutoDispatch.Data;
using AutoDispatch.Dtos.Data;
using AutoDispatch.Dtos.Requests;
using AutoDispatch.Dtos.Responses;
using AutoDispatch.Logic.DataServices.Wrappers;

namespace AutoDispatch.Logic.DataServices {
    /// <summary>
    ///     Represents data service for AutoDispatch Web API: Api/Dispatch/Request и long-polling Api/Dispatch/Response (AI/wiki/protocol.md).
    ///     Тело — EventRequest в JSON Newtonsoft с $type, Content-Type x-www-form-urlencoded, как V1 (сервер читает поток) </summary>
    /// <remarks>Zip/Json: LoadLoads 10/17sec,LoadSetupPackets 7/9sec/. Вариант с RequestZip/ResponseZip в V1 был закомментирован и не перенесён</remarks>
    public class EngineDataService : BaseDataService {

        #region [ Private Fields ]

        /// <summary>
        ///     Gets request url </summary>
        private string RequestUrl => "Api/Dispatch/Request";
        /// <summary>
        ///     Gets response url </summary>
        private string ResponseUrl => "Api/Dispatch/Response";
        /// <summary>
        ///     Таймаут long-polling (решено 2026-11-25) </summary>
        private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(100);

        #endregion [ Private Fields ]

        public EngineDataService(HttpClient http) : base(http) { }

        #region [ Public Methods. Serialize as JSON ]

        /// <summary>
        ///     Sends event and try to get response </summary>
        /// <remarks>
        /// Write input data to db
        /// </remarks>
        /// <param name="eventRequest">Request data</param>
        /// <returns>Wrapper on Response Data</returns>
        public async Task<EventResponseWrapper> RequestAsync(EventRequestWrapper eventRequest) {
            try {
                var (data, size) = await PostEventAsync(RequestUrl, eventRequest.Request);
                return new EventResponseWrapper(data) { Size = size };
            } catch (Exception e) {
                return new EventResponseWrapper(e);
            }
        }

        /// <summary>
        ///     Trys to get response </summary>
        /// <remarks> Result operation doesn't write to log </remarks>
        /// <param name="eventId">Last event id that occurred</param>
        /// <param name="eventTypes">Type of event</param>
        /// <returns>Wrapper on Response Data</returns>
        public async Task<EventResponseWrapper> ResponseAsync(int? eventId, byte[] eventTypes) {
            var session = UserSession.Current;
            var requestData = new EventNotificationRequestData(session.UserId, eventId, eventTypes);
            var eventRequest = new EventRequest() { Data = requestData };
            try {
                // сервер отвечает не позже EventWaitTimeout (30 с): молча оборванная связь замечается за ResponseTimeout,
                // а не за общий таймаут клиента (10 минут — под Request с файлами)
                using (var timeout = new CancellationTokenSource(ResponseTimeout)) {
                    var (data, size) = await PostEventAsync(ResponseUrl, eventRequest, timeout.Token);
                    return new EventResponseWrapper(data) { Size = size };
                }
            } catch (Exception e) {
                return new EventResponseWrapper(e);
            }
        }

        #endregion [ Public Methods ]

        /// <summary>
        ///     V1: HttpWebRequest бросал WebException на ответ не 2xx — здесь HttpRequestException с кодом ответа
        ///     (по нему EngineManager отличает 401 и неповторяемые 4xx) и текстом ошибки сервера { error }.
        ///     size — длина ответа после распаковки gzip (JSON — латиница, символы ≈ байты), для Slow request и записи старта
        ///     (AI/wiki/logging.md п. 4.3); размер по сети — в nginx access.log </summary>
        private async Task<(EventResponse data, long size)> PostEventAsync(string url, EventRequest eventRequest, CancellationToken cancellation = default) {
            using (var request = CreateRequest(HttpMethod.Post, url)) {
                string strRequest = JsonExtension.SerializeObject(eventRequest);
                request.Content = new StringContent(strRequest, Encoding.UTF8, "application/x-www-form-urlencoded");
                using (var response = await Http.SendAsync(request, cancellation)) {
                    string strResult = await response.Content.ReadAsStringAsync(cancellation);
                    if (response.IsSuccessStatusCode == false) {
                        throw new HttpRequestException(ReadError(strResult) ?? $"Server responded {(int)response.StatusCode}", null, response.StatusCode);
                    }
                    return (JsonExtension.DeserializeObject<EventResponse>(strResult), strResult.Length);
                }
            }
        }
    }
}
