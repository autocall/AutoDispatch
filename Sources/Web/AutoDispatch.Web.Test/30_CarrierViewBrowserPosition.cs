using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using AutoDispatch.Web.Logic.WebServices.CarrierView;

namespace AutoDispatch.Web.Test;

/// <summary>
///     B22 (AI/wiki/bugs.md): позиция CarrierView из браузера (водитель отслеживается по ссылке, без приложения) приходит с
///     "rotation": null. Тело webhook разбирается настройками Newtonsoft от MVC (AddNewtonsoftJson) — при rotation типа float
///     разбор падал, модель приходила null и позиция отбрасывалась как «request without load». Тело — как в бою 2026-12-16
///     (груз 56532, трекер 111090), телефон и груз тестовые </summary>
public class CarrierViewBrowserPosition_Test {

    [Fact]
    public void Test01_BrowserPositionWithNullRotation() {
        var body = "{\"load\":{\"id\":111090,\"driver_phone\":\"+10000000000\",\"load_id\":\"1\",\"route_started\":false," +
                   "\"track_driver\":{\"phone\":\"+10000000000\",\"app_status\":\"tracking\",\"last_request_time_utc\":1797427005}," +
                   "\"driver_is_late\":false,\"time_left_sec\":6573,\"distance_left_meters\":179769,\"statuses\":[\"active\",\"active_on_time\"]," +
                   "\"locations\":[{\"id\":1,\"type\":\"pickup\",\"comment\":null,\"arrived_utc\":null},{\"id\":2,\"type\":\"destination\",\"comment\":null,\"arrived_utc\":null}]}," +
                   "\"position\":{\"driver_phone\":\"+10000000000\",\"type\":\"browser\",\"rotation\":null,\"address\":\"Test, PA\"," +
                   "\"latitude\":\"40.1930397\",\"longitude\":\"-74.7611800\",\"late_secs\":null,\"stopped_duration\":null,\"drive_duration\":null," +
                   "\"paused_duration\":null,\"local_time\":\"12\\/16 7:44AM\",\"created_at_utc\":1797425066,\"location_type\":\"browser\"}}";

        var model = JsonConvert.DeserializeObject<CarrierViewUpdateLocationRequest>(body, new MvcNewtonsoftJsonOptions().SerializerSettings);

        Assert.Equal(111090, model.load.id);
        Assert.Equal("browser", model.position.type);
        Assert.Null(model.position.rotation);
        Assert.Equal(40.1930397f, model.position.latitude);
        Assert.Equal(-74.76118f, model.position.longitude);
    }
}
