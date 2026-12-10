using LinqToDB;
using LinqToDB.Async;
using AutoDispatch.Web.Common.Exceptions;
using AutoDispatch.Web.Data.Entities;
using AutoDispatch.Web.Data.Repositories;
using AutoDispatch.Web.Logic.Dtos;

namespace AutoDispatch.Web.Logic.Services;

public class CompanyService : BaseService {

    private IRepository<Company> Rep => base.Rep<Company>();

    public CompanyService(ServicesHost host) : base(host) { }

    /// <summary>
    ///     deleted — только удалённые, иначе только активные; name — подстрока названия, пусто — все </summary>
    public async Task<List<CompanyDto>> GetAllAsync(bool deleted, string name = null) {
        name = String.IsNullOrWhiteSpace(name) ? null : name.Trim();
        var models = await Rep.GetAll(true).Where(e => e.IsDeleted == deleted && (name == null || e.Name.Contains(name)))
            .OrderBy(e => e.Name).ToListAsync();
        var dtos = Mapper.Map<List<CompanyDto>>(models);
        // как по ссылке Users: /Admin/Users по умолчанию показывает только активных (AutoCall V3)
        var counts = (await UnitOfWork.Context.GetTable<AdUser>().Where(e => e.IsDeleted == false)
            .GroupBy(e => e.CompanyId).Select(g => new { CompanyId = g.Key, Count = g.Count() }).ToListAsync())
            .ToDictionary(e => e.CompanyId, e => e.Count);
        foreach (var dto in dtos) {
            dto.UsersCount = counts.GetValueOrDefault(dto.Id);
        }
        return dtos;
    }

    public async Task<CompanyDto> GetAsync(Guid id) {
        var model = await Rep.GetByIdAsync(id);
        return Mapper.Map<CompanyDto>(model);
    }

    public async Task<CompanyDto> CreateAsync(CreateCompanyDto dto, Guid userId) {
        var model = Mapper.Map<Company>(dto);
        await Rep.InsertAsync(model, userId);
        return await GetAsync(model.Id);
    }

    public async Task<CompanyDto> UpdateAsync(UpdateCompanyDto dto, Guid userId) {
        var model = Mapper.Map<Company>(dto);
        await Rep.UpdateAsync<ICompanyUpdateMap>(model, userId);
        return await GetAsync(dto.Id);
    }

    public async Task DeleteAsync(Guid id, Guid userId) {
        if (id == Company.SystemCompanyId) {
            throw new InfoException("System company cannot be deleted");
        }
        await Rep.UpdateIsDeletedAsync(id, true, userId);
    }

    public async Task RestoreAsync(Guid id, Guid userId) {
        await Rep.UpdateIsDeletedAsync(id, false, userId);
    }
}
