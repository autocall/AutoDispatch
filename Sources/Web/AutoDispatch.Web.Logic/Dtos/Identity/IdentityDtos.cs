using AutoDispatch.Web.Data.Enums;

namespace AutoDispatch.Web.Logic.Dtos.Identity;

public class AdUserDto {
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string UserName { get; set; }
    public string Email { get; set; }
    public string TimeZoneId { get; set; }
    public DateTime CreatedDateTime { get; set; }
    public bool IsDeleted { get; set; }
}

public class AdRoleDto {
    public Guid Id { get; set; }
    public string Name { get; set; }
}

/// <summary>
///     Модель главной страницы сайта (HomeController) </summary>
public class IdentityDto {
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string UserName { get; set; }
    public string Email { get; set; }
    public string TimeZoneId { get; set; }
    public List<string> Roles { get; set; }
}

/// <summary>
///     Строка списка пользователей в админке: одна роль на пользователя </summary>
public class UserDto {
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string CompanyName { get; set; }
    public string UserName { get; set; }
    public string Email { get; set; }
    public string TimeZoneId { get; set; }
    public RoleEnum Role { get; set; }
    /// <summary>
    ///     Подпись агента на confirmation (V1 User/Index — Signature) </summary>
    public string Signature { get; set; }
    /// <summary>
    ///     Номер AutoPhone (V1 MicroSIPLogin); в админке только показывается </summary>
    public string SipLogin { get; set; }
    public DateTime CreatedDateTime { get; set; }
    public bool IsDeleted { get; set; }
    /// <summary>
    ///     Версия AutoDispatch App последнего входа из App; null — не входил или клиент ещё не передаёт версию </summary>
    public string ClientVersion { get; set; }
    /// <summary>
    ///     Последний запрос или успешный вход (App или сайт), UTC; null — за срок хранения не было </summary>
    public DateTime? LastSeen { get; set; }
    public bool Online { get; set; }
    /// <summary>
    ///     Запущенные App онлайн — у общего логина по одному на ПК </summary>
    public List<AutoDispatch.Web.Logic.Dtos.Log.OnlineAppDto> Apps { get; set; } = [];
    /// <summary>
    ///     ClientVersion ниже обязательной из манифеста ClickOnce </summary>
    public bool Outdated { get; set; }
}

/// <summary>
///     Фильтр /Admin/Users </summary>
public class UserFilterDto {
    public Guid? CompanyId { get; set; }
    public bool Deleted { get; set; }
    public string Email { get; set; }
    public UserActivityFilterEnum Activity { get; set; }
    /// <summary>
    ///     Только с версией App ниже обязательной </summary>
    public bool Outdated { get; set; }

    public UserFilterDto Clone() => (UserFilterDto)MemberwiseClone();
}

/// <summary>
///     Тег активности /Admin/Users: Day/Week/Month — видели за период; Inactive — видели раньше 30 дней; Never — ни входа, ни запросов </summary>
public enum UserActivityFilterEnum {
    All,
    Online,
    Day,
    Week,
    Month,
    Inactive,
    Never
}

public class CreateUserDto {
    public Guid CompanyId { get; set; }
    public string UserName { get; set; }
    public string Email { get; set; }
    public string TimeZoneId { get; set; }
    public RoleEnum Role { get; set; }
    public string Signature { get; set; }
    public string Password { get; set; }
}

public class UpdateUserDto {
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string UserName { get; set; }
    public string Email { get; set; }
    public string TimeZoneId { get; set; }
    public RoleEnum Role { get; set; }
    public string Signature { get; set; }
    /// <summary>
    ///     Пусто — пароль не меняется </summary>
    public string Password { get; set; }
}
