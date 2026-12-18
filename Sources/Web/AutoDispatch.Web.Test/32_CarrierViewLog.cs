using AutoDispatch.Web.Common.Extensions;
using AutoDispatch.Web.Logic.WebServices.CarrierView;

namespace AutoDispatch.Web.Test;

/// <summary>
///     Ответ CarrierView на создание, изменение и выключение трекера — строка лога (CarrierViewWebService.DescribeResponse), полный
///     ответ — в Details. Отказ приходит с HTTP 200 и success: false; до 2026-12-18 он был виден только как UI error в App (bugs B24).
///     Тексты отказов — как 2026-12-17; error_code в логе тогда не сохранялся, здесь — пример </summary>
public class CarrierViewLog_Test {

    private static string Describe(string json) =>
        CarrierViewWebService.DescribeResponse("CreateLoad: load 56578", DispatchJson.Deserialize<Response>(json));

    [Fact]
    public void Test01_Rejected() {
        var json = "{\"success\":false,\"error_code\":\"required_fields_errors\",\"errors\":{\"locations.0.address\":" +
                   "[\"Addresses not found by '152 US Highway 206 S Unit 17A, Hillsborough, NJ 08844'\"]}}";
        Assert.Equal("CarrierView CreateLoad: load 56578 — rejected (required_fields_errors): locations.0.address: " +
                     "Addresses not found by '152 US Highway 206 S Unit 17A, Hillsborough, NJ 08844'", Describe(json));
    }

    /// <summary> Несколько полей и текстов — все в строке, как CombineErrors показывает их в App </summary>
    [Fact]
    public void Test02_SeveralErrors() {
        var json = "{\"success\":false,\"error_code\":\"required_fields_errors\",\"errors\":{" +
                   "\"locations.0.address\":[\"Several addresses match '25401 Elliot Road, Defiance, OH 43512'\",\"send the full address\"]," +
                   "\"driver_phone\":[\"The driver phone field is required.\"]}}";
        Assert.Equal("CarrierView CreateLoad: load 56578 — rejected (required_fields_errors): " +
                     "locations.0.address: Several addresses match '25401 Elliot Road, Defiance, OH 43512'. send the full address; " +
                     "driver_phone: The driver phone field is required.", Describe(json));
    }

    [Fact]
    public void Test03_WithoutErrors() {
        Assert.Equal("CarrierView CreateLoad: load 56578 — rejected (load_not_found): ",
            Describe("{\"success\":false,\"error_code\":\"load_not_found\"}"));
    }

    [Fact]
    public void Test04_Ok() {
        var json = "{\"success\":true,\"data\":{\"id\":111390,\"driver_phone\":\"+10000000000\",\"load_id\":\"56578\"," +
                   "\"locations\":[{\"id\":1,\"type\":\"pickup\"},{\"id\":2,\"type\":\"destination\"}]}}";
        Assert.Equal("CarrierView CreateLoad: load 56578 — OK", Describe(json));
        Assert.Equal(111390, DispatchJson.Deserialize<Response>(json).data.id);
    }
}
