namespace AutoDispatch.Web.Logic.Dtos;

public class CompanyDto : BaseDto {
    public string Name { get; set; }
    /// <summary> Активные пользователи компании — заполняется только в списке админки </summary>
    public int UsersCount { get; set; }
}

public class CreateCompanyDto {
    public string Name { get; set; }
}

public class UpdateCompanyDto {
    public Guid Id { get; set; }
    public string Name { get; set; }
}
