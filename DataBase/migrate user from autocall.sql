-- Перенос одного пользователя V1 (autocall) в autodispatch по email — если после запуска объявится пользователь, которого блок 0
-- «migrate from autocall dispatch.sql» не перенёс (нет входа за год, статус не allowed) или перенёс не всё (роли, настройки App).
-- AI/wiki/data-migration.md «Перенос одного пользователя». Выполнять под sa на db.myautocall.net, целиком.
-- По умолчанию — на сухую (@commit = 0): показывает, что найдено и что будет добавлено, и откатывает; @commit = 1 — записать.
--
-- Только добавляет, ничего не удаляет и не перезаписывает: после запуска пользователь мог сменить в autodispatch пароль, роли, настройки.
--   * пользователя нет в autodispatch — создаётся как в блоке 0 (пароль, SecurityStamp, имя, телефон, софтфон, подпись — из V1) с ролями и настройками App;
--   * уже есть (тот же Id) — его строка не трогается, добавляются только недостающие роли и секции настроек;
--   * в autodispatch другой пользователь с этим email или этот удалён — стоп, решать руками.
-- Стоп и если: email не найден в V1 (или найден у нескольких не удалённых); компании пользователя нет в autodispatch (данные компании
-- не переносились — перенос компании после запуска — отдельная задача); в V1 у пользователя нет ни одной роли AutoDispatch.
-- Удалённый (IsDeleted) или не allowed (VerifyId <> 2) в V1 переносится только с @ignoreStatus = 1 — его заблокировали или не подтвердили намеренно.

use autodispatch;
set nocount on;
set xact_abort on;
set quoted_identifier on;   -- sqlcmd по умолчанию off — тогда insert в таблицы с индексами на вычисляемых столбцах падает (Msg 1934)

declare @email        nvarchar(256) = N'user@example.com';
declare @ignoreStatus bit = 0;
declare @commit       bit = 0;
declare @systemUserId uniqueidentifier = '00000000-0000-0000-0000-000000001000';

-------- 1. пользователь в V1 --------
if object_id('tempdb..#found') is not null drop table #found;
select u.Id, u.CompanyId,
       coalesce(nullif(ltrim(rtrim(u.Name)), ''), u.Email) as UserName,
       u.Email, u.PasswordHash, u.SecurityStamp, u.PhoneNumber, u.LockoutEnabled, u.LockoutEndDateUtc,
       u.CreatedDate, u.LastModifiedDate, u.IsDeleted, u.VerifyId,
       left(nullif(ltrim(rtrim(u.MicroSIPLogin)), ''), 10) as SipLogin, left(nullif(u.MicroSIPPassword, ''), 50) as SipPassword,
       left(nullif(ltrim(rtrim(u.Signature)), ''), 64) as Signature
into #found
from autocall.dbo.Users u
where upper(u.Email) = upper(@email);

-- одноимённые email в V1: берётся единственный не удалённый, иначе единственный вообще
if object_id('tempdb..#v1') is not null drop table #v1;
select f.* into #v1 from #found f
where (select count(*) from #found where IsDeleted = 0) = 1 and f.IsDeleted = 0
   or (select count(*) from #found) = 1;

-- роли AutoDispatch в V1 (как блок 0.2)
if object_id('tempdb..#role') is not null drop table #role;
select distinct ur.UserId as LegacyUserId, r.Name as RoleName,
       cast(case replace(r.Name, ' ', '')
           when 'Agent'      then '00000000-0000-0000-0000-000000000001'
           when 'Warehouse'  then '00000000-0000-0000-0000-000000000002'
           when 'Dispatcher' then '00000000-0000-0000-0000-000000000003'
           when 'Sales'      then '00000000-0000-0000-0000-000000000004'
           when 'Accounting' then '00000000-0000-0000-0000-000000000005'
           when 'Owner'      then '00000000-0000-0000-0000-000000000006'
           when 'Admin'      then '00000000-0000-0000-0000-000000000007'
       end as uniqueidentifier) as RoleId
into #role
from autocall.dbo.UserRoles ur
join autocall.dbo.Roles r on r.Id = ur.RoleId
where ur.UserId in (select Id from #found)
  and replace(r.Name, ' ', '') in ('Agent', 'Warehouse', 'Dispatcher', 'Sales', 'Accounting', 'Owner', 'Admin');

-------- 2. что есть сейчас --------
select 'V1' as [source], f.Id, f.Email, f.UserName, c.CompanyName as Company, f.CompanyId,
       case when exists (select 1 from dbo.Company x where x.Id = f.CompanyId) then 'yes' else 'NO' end as CompanyInAutodispatch,
       f.IsDeleted, f.VerifyId, f.LastModifiedDate as AppLogin,
       (select max(s.LastActivity) from autocall_reference.dbo.Session s where s.CreatedById = f.Id) as WebLogin,
       (select string_agg(r.RoleName, ', ') from #role r where r.LegacyUserId = f.Id) as DispatchRoles,
       case when exists (select 1 from #v1 v where v.Id = f.Id) then 'selected' else '' end as [use]
from #found f
left join autocall.dbo.Company c on c.EntityId = f.CompanyId;

select 'autodispatch' as [source], x.Id, x.Email, x.UserName, x.CompanyId, x.IsDeleted,
       (select string_agg(convert(varchar(36), ur.RoleId), ', ') from dbo.IdentityUserRoles ur where ur.UserId = x.Id) as RoleIds,
       (select count(*) from dbo.UserSetting us where us.UserId = x.Id) as SettingSections
from dbo.IdentityUsers x
where x.NormalizedEmail = upper(@email) or x.Id in (select Id from #found);

-------- 3. проверки --------
declare @id uniqueidentifier = (select Id from #v1);
if @id is null begin
    raiserror ('Стоп: email не найден в autocall.dbo.Users или у него несколько не удалённых записей (список выше).', 16, 1); return;
end;
if not exists (select 1 from dbo.Company x join #v1 v on v.CompanyId = x.Id) begin
    raiserror ('Стоп: компании пользователя нет в autodispatch — её данные не переносились.', 16, 1); return;
end;
if not exists (select 1 from #role where LegacyUserId = @id) begin
    raiserror ('Стоп: в V1 у пользователя нет ни одной роли AutoDispatch (Agent, Warehouse, Dispatcher, Sales, Accounting, Owner, Admin).', 16, 1); return;
end;
if @ignoreStatus = 0 and exists (select 1 from #v1 where IsDeleted = 1 or VerifyId <> 2) begin
    raiserror ('Стоп: в V1 пользователь удалён или не allowed (VerifyId <> 2). Перенести всё равно — @ignoreStatus = 1.', 16, 1); return;
end;
if exists (select 1 from dbo.IdentityUsers x where x.NormalizedEmail = upper(@email) and x.Id <> @id) begin
    raiserror ('Стоп: в autodispatch есть другой пользователь с этим email (заведён вручную) — решать руками.', 16, 1); return;
end;
if exists (select 1 from dbo.IdentityUsers x where x.Id = @id and x.IsDeleted = 1) begin
    raiserror ('Стоп: пользователь в autodispatch удалён — восстанавливать руками.', 16, 1); return;
end;

-------- 4. перенос: только недостающее --------
begin tran;

declare @userAdded int = 0, @rolesAdded int = 0, @settingsAdded int = 0;

if not exists (select 1 from dbo.IdentityUsers where Id = @id) begin
    -- NormalizedUserName уникален: при совпадении отображаемого имени добавляется email (как блок 0.2)
    update #v1 set UserName = UserName + ' (' + Email + ')'
    where exists (select 1 from dbo.IdentityUsers x where x.NormalizedUserName = upper(#v1.UserName) collate database_default);

    insert into dbo.IdentityUsers (Id, CompanyId, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash, SecurityStamp,
        ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnd, LockoutEnabled, AccessFailedCount, TimeZoneId,
        CreatedDateTime, ModifiedDateTime, CreatedId, ModifiedId, IsDeleted, Signature, SipLogin, SipPassword)
    select u.Id, u.CompanyId, u.UserName, upper(u.UserName), u.Email, upper(u.Email), 1, u.PasswordHash, u.SecurityStamp,
        lower(convert(varchar(36), newid())), u.PhoneNumber, 0, 0, u.LockoutEndDateUtc, u.LockoutEnabled, 0, 'UTC',
        u.CreatedDate, u.LastModifiedDate, @systemUserId, @systemUserId, 0, u.Signature, u.SipLogin, u.SipPassword
    from #v1 u;
    set @userAdded = @@rowcount;
end;

insert into dbo.IdentityUserRoles (UserId, RoleId)
select distinct r.LegacyUserId, r.RoleId
from #role r
where r.LegacyUserId = @id
  and not exists (select 1 from dbo.IdentityUserRoles x where x.UserId = r.LegacyUserId and x.RoleId = r.RoleId);
set @rolesAdded = @@rowcount;

-- настройки App — как блок 0.5, только секции, которых у пользователя ещё нет
insert into dbo.UserSetting (UserId, Section, Json, ModifiedDateTime)
select u.Id, j.[key],
    case
        when j.[key] = 'BoardsSettings2' then
            (select '{' + string_agg(cast('"' + b.[key] + '":' + b.value as nvarchar(max)), ',') + '}' from openjson(j.value) b where b.[key] like 'Dispatch%')
        when j.value like '{"$type":"System.Byte`[`], mscorlib","$value":"%' escape '`' then '"' + substring(j.value, 46, len(j.value) - 46)
        when j.type = 1 then '"' + string_escape(j.value, 'json') + '"'
        else j.value
    end,
    sysutcdatetime()
from #v1 u
join autocall.dbo.Settings s on s.UserId = u.Id
cross apply openjson(cast(decompress(s.Binary) as nvarchar(max))) j
where j.type <> 0
  and j.[key] in ('BoardsSettings2', 'FiltersColumns', 'DefaultLoadSettings', 'DatCompaniesDialogGridView',
      'EquipmentsDialogGridViewDrivers', 'EquipmentsDialogGridViewTrucks', 'EquipmentsDialogGridViewTrailers',
      'EquipmentsDialogGridViewWarehouses', 'EquipmentsDialogGridViewYards',
      'SelectedCarrierCompany', 'SelectedBrokerCompany', 'ScanEmail', 'ScanBW', 'ScanADF', 'SearchTrailerWarehouseMode', 'CallServiceSettings')
  and not exists (select 1 from dbo.UserSetting x where x.UserId = u.Id and x.Section = j.[key] collate database_default);
set @settingsAdded = @@rowcount;

select case when @commit = 1 then 'COMMIT' else 'DRY RUN — rollback' end as [mode],
       @userAdded as [user added], @rolesAdded as [roles added], @settingsAdded as [setting sections added];

if @commit = 1 commit tran; else rollback tran;
