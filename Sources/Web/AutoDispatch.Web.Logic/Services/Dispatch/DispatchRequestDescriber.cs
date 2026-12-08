using AutoDispatch.Dtos.Data;
using AutoDispatch.Dtos.Dtos;

namespace AutoDispatch.Web.Logic.Services.Dispatch;

/// <summary>
///     Текст записи ленты действий пользователя (AI/wiki/logging.md п. 1): что изменил успешный запрос Api/Dispatch/Request — номер и Id
///     объекта из данных запроса (у груза номер — из ответа, новый груз получает его на сервере). Основные типы — switch без reflection,
///     остальные методы — только имя </summary>
public static class DispatchRequestDescriber {

    private const int MaxListed = 20;

    public static string Describe(string name, BaseEventRequestData data, BaseEventResponseData response) {
        var what = data switch {
            SaveLoadRequestData r => $"load {LoadNumber((response as SaveLoadResponseData)?.Load ?? r.Load)} ({r.Load?.EntityId}), " +
                                     (r.Load?.Index == null ? "created" : "updated") + (r.SaveInvoice ? ", invoice" : ""),
            SaveLoadsRequestData r => Loads((response as SaveLoadsResponseData)?.Loads ?? r.Loads),
            DeleteLoadRequestData r => $"load {r.LoadId}",
            DeleteLoadsRequestData r => Ids("loads", r.LoadIds),
            FixLoadRequestData r => $"load {r.LoadId}",
            LocationLoadChangedRequestData r => $"load {r.LoadId}, {Location(r.Location)}",
            LocationDriverChangedRequestData r => $"driver {r.DriverId}, {Location(r.Location)}",
            LocationTruckChangedRequestData r => $"truck {r.TruckId}, {Location(r.Location)}",
            LocationTrailerChangedRequestData r => $"trailer {r.TrailerId}, {Location(r.Location)}",
            LocationDatDriverChangedRequestData r => $"carrier driver {r.DatDriverId}, {Location(r.Location)}",
            SaveDatCompanyRequestData r => $"company {r.DatCompany?.Name} MC# {r.DatCompany?.McNumber} ({r.DatCompany?.EntityId})",
            DeleteDatCompanyRequestData r => $"company {r.DatCompanyId}",
            SaveSetupPacketRequestData r => $"setup packet {r.SetupPacket?.LegalName} ({r.SetupPacket?.EntityId})",
            SaveDriverRequestData r => $"driver {r.Driver?.Name} ({r.Driver?.EntityId})",
            DeleteDriverRequestData r => $"driver {r.DriverId}",
            SaveTruckRequestData r => $"truck {r.Truck?.Number} ({r.Truck?.EntityId})",
            SaveTrailerRequestData r => $"trailer {r.Trailer?.Number} ({r.Trailer?.EntityId})",
            SaveWarehouseRequestData r => $"warehouse {r.Warehouse?.Name} ({r.Warehouse?.EntityId})",
            SaveYardRequestData r => $"yard {r.Yard?.Name} ({r.Yard?.EntityId})",
            SaveDatDriverRequestData r => $"carrier driver {r.DatDriver?.Name} ({r.DatDriver?.EntityId})",
            FileSaveRequestData r => $"{r.File?.Name} of {r.File?.EntityId}, {r.File?.Data?.Length ?? 0} bytes",
            FileDeleteRequestData r => $"{r.File?.Name} of {r.File?.EntityId}",
            FileRenameRequestData r => $"{r.File?.Name} → {r.NewName} of {r.File?.EntityId}",
            UndoApplyRequestData r => $"{r.Type} {r.EntityId}",
            BindLoadsRequestData r => $"{r.ParentType} {r.ParentId?.ToString() ?? "none"}, {Ids("loads", r.LoadIds)}",
            InvoiceSendRequestData r => $"load {r.LoadId} to {String.Join(", ", r.Emails ?? [])}",
            InvoiceMergeRequestData r => $"load {r.LoadId}",
            ConfirmationSendRequestData r => $"load {r.LoadId} to {String.Join(", ", r.Emails ?? [])}",
            ConfirmedSendRequestData r => $"load {r.LoadId} to {String.Join(", ", r.Emails ?? [])}",
            SetupPacketInviteSendRequestData r => $"company {r.DatCompanyId} to {String.Join(", ", r.Emails ?? [])}{(r.Resend ? ", resend" : "")}",
            EnableCarrierViewTrackerRequestData r => $"load {r.LoadId}",
            DisableCarrierViewTrackerRequestData r => $"load {r.LoadId}",
            SyncCarrierViewTrackerRequestData r => $"tracker {r.TrakerId}",
            SendSmsRequestData r => $"to {r.ToPhone}",
            _ => null
        };
        return what == null ? name : $"{name}: {what}";
    }

    private static string LoadNumber(LoadDto load) {
        return load?.Index == null ? "new" : load.IndexString;
    }

    private static string Loads(List<LoadDto> loads) {
        if (loads == null) return "loads none";
        var listed = loads.Take(MaxListed).Select(l => $"{LoadNumber(l)} ({l.EntityId})");
        return $"loads {loads.Count}: {String.Join(", ", listed)}{(loads.Count > MaxListed ? ", …" : "")}";
    }

    private static string Ids(string what, List<Guid> ids) {
        if (ids == null) return $"{what} none";
        return $"{what} {ids.Count}: {String.Join(", ", ids.Take(MaxListed))}{(ids.Count > MaxListed ? ", …" : "")}";
    }

    private static string Location(LocationDto location) {
        return location == null ? "no location" : $"{location.Latitude}, {location.Longitude}";
    }
}
