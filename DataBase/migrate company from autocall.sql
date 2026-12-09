-- Перенос одной компании V1 (autocall) в работающий autodispatch: данные AutoDispatch и пользователи. Для компании, которая не попала
-- в перенос 2026-12-02 (нет событий d_Event с 2026-05-18), но нужна. AI/wiki/data-migration.md «Перенос одной компании».
-- Выполнять под sa на db.myautocall.net, целиком. По умолчанию — на сухую (@commit = 0): всё вставляется и откатывается, итоги показываются.
--
-- Отличия от «migrate from autocall dispatch.sql» (тот перезаливает таблицы целиком при выключенных FK — после запуска так нельзя):
--   * только вставка строк компании, ничего не удаляется и не меняется; FK не выключаются — вставка по зависимостям, одной транзакцией;
--   * Id сохраняются (EntityId и identity HistoryObject, HistoryLocation*, Event): в V1 они уникальны, новый сервер нумерует после max(Id)
--     переноса 2026-12-02, старые Id компании ниже — пересечение даст нарушение PK и откат всего;
--   * пользователи — все не удалённые allowed (VerifyId = 2) с ролью AutoDispatch, без окна по входу (решено 2026-12-09: логины заводятся
--     заранее и выдаются новым сотрудникам); blocked и waiting не переносятся (решено 2026-12-09, как 2026-11-13).
-- Остальное — как блоки 0–4 основного скрипта: снимки HistoryObject — на которые ссылаются перенесённые строки, плюс все снимки грузов
-- не в Paid; события — с HistoryId среди них или пустым; ссылки груза на чужие DatCompany/Shipper/Receiver/DispatchCompany обнуляются
-- (блок 6), так же ссылки положения груза на положения чужих трейлеров и DAT-водителей, которых нет в autodispatch; дубли контактов
-- карриеров убираются; настройки App — по секциям, только dispatch (блок 0.5).
-- Стоп: компании нет в autocall; компания уже есть в autodispatch (пользователей тогда — «migrate user from autocall.sql» по одному).
-- Файлы не копируются: на хост скопирован весь E:\Files, с каталогами неактивных компаний (AI/wiki/aws-host.md, «Перенос файлов»).
-- Кэши сервера по компании (DispatchService._companyToEvent и др.) заполняются при первом запросе — перезапуск контейнера не нужен.

use autodispatch;
set nocount on;
set xact_abort on;
set quoted_identifier on;   -- sqlcmd по умолчанию off — тогда insert в таблицы с индексами на вычисляемых столбцах падает (Msg 1934)

declare @companyId    uniqueidentifier = '0C1227CE-FF3C-4D0C-BF31-04F91225B33B';   -- Speed Freight Inc
declare @commit       bit = 0;
declare @systemUserId uniqueidentifier = '00000000-0000-0000-0000-000000001000';

-------- 1. компания в V1 --------
select c.EntityId, c.CompanyName, c.CreatedDate,
       (select max(e.CreatedDate) from autocall.dbo.d_Event e where e.CompanyId = c.EntityId) as LastEvent,
       (select count(*) from autocall.dbo.d_Load l where l.CompanyId = c.EntityId) as Loads,
       case when exists (select 1 from dbo.Company x where x.Id = c.EntityId) then 'YES' else 'no' end as InAutodispatch
from autocall.dbo.Company c
where c.EntityId = @companyId;

if not exists (select 1 from autocall.dbo.Company where EntityId = @companyId) begin
    raiserror ('Стоп: компании нет в autocall.dbo.Company.', 16, 1); return;
end;
if exists (select 1 from dbo.Company where Id = @companyId) begin
    raiserror ('Стоп: компания уже есть в autodispatch — данные повторно не переносятся; пользователей добавлять «migrate user from autocall.sql».', 16, 1); return;
end;

-------- 2. пользователи: роли AutoDispatch (как блок 0.2) и кто переносится --------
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
join autocall.dbo.Users u on u.Id = ur.UserId
where u.CompanyId = @companyId
  and replace(r.Name, ' ', '') in ('Agent', 'Warehouse', 'Dispatcher', 'Sales', 'Accounting', 'Owner', 'Admin');

select u.Email, u.Name, u.IsDeleted, u.VerifyId, u.LastModifiedDate as AppLogin,
       (select max(s.LastActivity) from autocall_reference.dbo.Session s where s.CreatedById = u.Id) as WebLogin,
       (select string_agg(r.RoleName, ', ') from #role r where r.LegacyUserId = u.Id) as DispatchRoles,
       case when u.IsDeleted = 1 then 'skip: deleted'
            when u.VerifyId <> 2 then 'skip: not allowed (VerifyId ' + cast(u.VerifyId as varchar(3)) + ')'
            when not exists (select 1 from #role r where r.LegacyUserId = u.Id) then 'skip: no AutoDispatch role'
            when exists (select 1 from dbo.IdentityUsers x where x.NormalizedEmail = upper(u.Email) collate database_default) then 'skip: email already in autodispatch'
            else 'migrate' end as [action]
from autocall.dbo.Users u
where u.CompanyId = @companyId
order by u.IsDeleted, u.VerifyId, u.Email;

if object_id('tempdb..#user') is not null drop table #user;
select
    u.Id, u.CompanyId,
    coalesce(nullif(ltrim(rtrim(u.Name)), ''), u.Email) as UserName,
    u.Email, u.PasswordHash, u.SecurityStamp, u.PhoneNumber, u.LockoutEnabled, u.LockoutEndDateUtc,
    u.CreatedDate, u.LastModifiedDate,
    left(nullif(ltrim(rtrim(u.MicroSIPLogin)), ''), 10) as SipLogin, left(nullif(u.MicroSIPPassword, ''), 50) as SipPassword,
    left(nullif(ltrim(rtrim(u.Signature)), ''), 64) as Signature
into #user
from autocall.dbo.Users u
where u.CompanyId = @companyId
  and u.IsDeleted = 0
  and u.VerifyId = 2
  and exists (select 1 from #role r where r.LegacyUserId = u.Id)
  and not exists (select 1 from dbo.IdentityUsers x where x.NormalizedEmail = upper(u.Email) collate database_default);

-- одинаковые отображаемые имена: NormalizedUserName уникален — к повторам добавляется email (как блок 0.2)
update u set UserName = u.UserName + ' (' + u.Email + ')'
from #user u
where exists (select 1 from #user x where upper(x.UserName) = upper(u.UserName) collate database_default and x.Id <> u.Id)
   or exists (select 1 from dbo.IdentityUsers x where x.NormalizedUserName = upper(u.UserName) collate database_default);

-------- 3. снимки HistoryObject компании (как блок 3, только по @companyId) --------
if object_id('tempdb..#keep') is not null drop table #keep;
with refs as (
        select HistoryId as Id from autocall.dbo.d_Load where CompanyId = @companyId and HistoryId is not null
        union select hl.HistoryId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId where l.CompanyId = @companyId
        union select hl.HistoryWarehouseId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId where l.CompanyId = @companyId and hl.HistoryWarehouseId is not null
        union select hl.HistoryDatCompanyId from autocall.dbo.d_HistoryLocationLoad hl join autocall.dbo.d_Load l on l.EntityId = hl.LoadId where l.CompanyId = @companyId and hl.HistoryDatCompanyId is not null
        union select HistoryId from autocall.dbo.d_Driver      where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_Truck       where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_Trailer     where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_Warehouse   where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_Yard        where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_DatCompany  where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_DatDriver   where CompanyId = @companyId
        union select HistoryId from autocall.dbo.d_SetupPacket where CompanyId = @companyId
        union select hl.HistoryId from autocall.dbo.d_HistoryLocationTruck hl join autocall.dbo.d_Truck d on d.EntityId = hl.TruckId where d.CompanyId = @companyId
        union select hl.HistoryId from autocall.dbo.d_HistoryLocationTrailer hl join autocall.dbo.d_Trailer d on d.EntityId = hl.TrailerId where d.CompanyId = @companyId
        union select hl.HistoryId from autocall.dbo.d_HistoryLocationDriver hl join autocall.dbo.d_Driver d on d.EntityId = hl.DriverId where d.CompanyId = @companyId
        union select hl.HistoryId from autocall.dbo.d_HistoryLocationDatDriver hl join autocall.dbo.d_DatDriver d on d.EntityId = hl.DatDriverId where d.CompanyId = @companyId)
select x.Id
into #keep
from (
    select Id from autocall.dbo.d_HistoryObject where Id in (select Id from refs)
    union
    select h.Id from autocall.dbo.d_HistoryObject h
      join autocall.dbo.d_Load l on l.EntityId = h.ReferenceId
     where l.CompanyId = @companyId and l.IsDeleted = 0 and l.Status <> 6) x;

-- setup packets компании: по ним отбираются контакты, страховые агентства, фактор-компании и рекомендации (как блок 1)
if object_id('tempdb..#sp') is not null drop table #sp;
select EntityId, FactoringCompanyId, ConfidantContactId, CorporateContactId, SalesContactId, DispatchContactId, AfterHourContactId,
       GeneralLiabilityInsuranceAgencyId, AutoInsuranceAgencyId, CargoInsuranceAgencyId, WorkersCompensationInsuranceAgencyId
into #sp
from autocall.dbo.d_SetupPacket
where CompanyId = @companyId;

-------- 4. перенос: одна транзакция, порядок — по FK --------
declare @n table ([table] varchar(40), [rows] int);

begin tran;

-- снимки первыми: на них ссылаются HistoryId объектов, положений и событий
set identity_insert dbo.HistoryObject on;
insert into dbo.HistoryObject ([Id], [Data], [CreatedDate], [ReferenceId], [GroupId], [Undo])
select h.[Id], h.[Data], h.[CreatedDate], h.[ReferenceId], h.[GroupId], h.[Undo]
from autocall.dbo.d_HistoryObject h
where h.Id in (select Id from #keep);
insert into @n values ('HistoryObject', @@rowcount);
set identity_insert dbo.HistoryObject off;

-- Company (как блок 0.3)
insert into dbo.Company (Id, Name, CreatedDateTime, CreatedById, ModifiedDateTime, ModifiedById, IsDeleted)
select c.EntityId, left(c.CompanyName, 100), c.CreatedDate, @systemUserId, c.LastModifiedDate, @systemUserId, 0
from autocall.dbo.Company c
where c.EntityId = @companyId;
insert into @n values ('Company', @@rowcount);

-- d_ActualCompany -> DispatchCompany
insert into dbo.DispatchCompany ([EntityId], [LogoSmall], [LogoBig], [McNumber], [CompanyId], [LegalName], [PhysicalAddress], [MailingAddress], [ShippersPhone], [CellPhone], [WorkPhone], [WorkFax], [WorkEmail], [PaymentInstructions], [SMTP_Email], [SMTP_Password], [SMTP_Host], [SMTP_Port], [SMS_Phone], [ConfirmationFile], [BOLFile], [InvoiceFile], [BnsfLogin], [BnsfPassword], [BnsfLastMessage], [BnsfLastDone], [BnsfCookies], [SubmitRates], [SMTP_SchemeEmail], [SMTP_SchemePassword], [SMTP_SchemeHost], [SMTP_SchemePort], [BoardType], [NextConfirmationNumber], [NextInvoiceNumber], [NextLoadNumber], [InvoiceNumberAsLoadNumber], [NextLoadExtra], [CarrierViewToken], [FactoringCompanyJson], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[LogoSmall], s.[LogoBig], s.[McNumber], s.[CompanyId], s.[LegalName], s.[PhysicalAddress], s.[MailingAddress], s.[ShippersPhone], s.[CellPhone], s.[WorkPhone], s.[WorkFax], s.[WorkEmail], s.[PaymentInstructions], s.[SMTP_Email], s.[SMTP_Password], s.[SMTP_Host], s.[SMTP_Port], s.[SMS_Phone], s.[ConfirmationFile], s.[BOLFile], s.[InvoiceFile], s.[BnsfLogin], s.[BnsfPassword], s.[BnsfLastMessage], s.[BnsfLastDone], s.[BnsfCookies], s.[SubmitRates], s.[SMTP_SchemeEmail], s.[SMTP_SchemePassword], s.[SMTP_SchemeHost], s.[SMTP_SchemePort], s.[BoardType], s.[NextConfirmationNumber], s.[NextInvoiceNumber], s.[NextLoadNumber], s.[InvoiceNumberAsLoadNumber], s.[NextLoadExtra], s.[CarrierViewToken], s.[FactoringCompanyJson], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_ActualCompany s
where s.CompanyId = @companyId;
insert into @n values ('DispatchCompany', @@rowcount);

-- d_ActualCompanyCustom -> DispatchCompanyCustom
insert into dbo.DispatchCompanyCustom ([EntityId], [DispatchCompanyId], [Name], [Type], [Params], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[ActualCompanyId], s.[Name], s.[Type], s.[Params], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_ActualCompanyCustom s
where s.ActualCompanyId in (select EntityId from autocall.dbo.d_ActualCompany where CompanyId = @companyId);
insert into @n values ('DispatchCompanyCustom', @@rowcount);

-- d_CompanyCustomStatus -> CompanyCustomStatus
insert into dbo.CompanyCustomStatus ([EntityId], [Name], [CompanyId], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[Name], s.[CompanyId], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_CompanyCustomStatus s
where s.CompanyId = @companyId;
insert into @n values ('CompanyCustomStatus', @@rowcount);

-- d_CustomerCompany -> CustomerCompany
insert into dbo.CustomerCompany ([EntityId], [Name], [Contacts], [CompanyId], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[Name], s.[Contacts], s.[CompanyId], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_CustomerCompany s
where s.CompanyId = @companyId;
insert into @n values ('CustomerCompany', @@rowcount);

-- d_ShipperReceiverCompany -> ShipperReceiverCompany
insert into dbo.ShipperReceiverCompany ([EntityId], [Name], [Contacts], [CompanyId], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[Name], s.[Contacts], s.[CompanyId], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_ShipperReceiverCompany s
where s.CompanyId = @companyId;
insert into @n values ('ShipperReceiverCompany', @@rowcount);

-- d_DefectRepair -> DefectRepair
insert into dbo.DefectRepair ([EntityId], [CompanyId], [Date], [Cost], [Comment], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[CompanyId], s.[Date], s.[Cost], s.[Comment], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_DefectRepair s
where s.CompanyId = @companyId;
insert into @n values ('DefectRepair', @@rowcount);

-- d_Yard -> Yard
insert into dbo.Yard ([EntityId], [Name], [Address], [City], [Latitude], [Longitude], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId])
select s.[EntityId], s.[Name], s.[Address], s.[City], s.Location.Lat, s.Location.Long, s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId]
from autocall.dbo.d_Yard s
where s.CompanyId = @companyId;
insert into @n values ('Yard', @@rowcount);

-- d_Warehouse -> Warehouse
insert into dbo.Warehouse ([EntityId], [Name], [Address], [City], [Latitude], [Longitude], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId])
select s.[EntityId], s.[Name], s.[Address], s.[City], s.Location.Lat, s.Location.Long, s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId]
from autocall.dbo.d_Warehouse s
where s.CompanyId = @companyId;
insert into @n values ('Warehouse', @@rowcount);

-- d_SetupPacketContact, d_SetupPacketInsuranceAgency, d_SetupPacketFactoringCompany — до SetupPacket (FK); уже перенесённые не повторяются
insert into dbo.SetupPacketContact ([EntityId], [Contact], [Phone], [Email], [Title], [Cell], [Fax])
select s.[EntityId], s.[Contact], s.[Phone], s.[Email], s.[Title], s.[Cell], s.[Fax]
from autocall.dbo.d_SetupPacketContact s
where s.EntityId in (select ConfidantContactId from #sp union select CorporateContactId from #sp union select SalesContactId from #sp union select DispatchContactId from #sp union select AfterHourContactId from #sp)
  and not exists (select 1 from dbo.SetupPacketContact x where x.EntityId = s.EntityId);
insert into @n values ('SetupPacketContact', @@rowcount);

insert into dbo.SetupPacketInsuranceAgency ([EntityId], [CompanyName], [Phone], [Fax], [Email], [Number])
select s.[EntityId], s.[CompanyName], s.[Phone], s.[Fax], s.[Email], s.[Number]
from autocall.dbo.d_SetupPacketInsuranceAgency s
where s.EntityId in (select GeneralLiabilityInsuranceAgencyId from #sp union select AutoInsuranceAgencyId from #sp union select CargoInsuranceAgencyId from #sp union select WorkersCompensationInsuranceAgencyId from #sp)
  and not exists (select 1 from dbo.SetupPacketInsuranceAgency x where x.EntityId = s.EntityId);
insert into @n values ('SetupPacketInsuranceAgency', @@rowcount);

-- фактор-компании блок 1 перенёс все; здесь — только недостающие из setup packet компании
insert into dbo.SetupPacketFactoringCompany ([EntityId], [CreatedDate], [Address], [Name], [City], [ZipCode], [Email], [StateId], [CountryId])
select s.[EntityId], s.[CreatedDate], s.[Address], s.[Name], s.[City], s.[ZipCode], s.[Email], s.[StateId], s.[CountryId]
from autocall.dbo.d_SetupPacketFactoringCompany s
where s.EntityId in (select FactoringCompanyId from #sp)
  and not exists (select 1 from dbo.SetupPacketFactoringCompany x where x.EntityId = s.EntityId);
insert into @n values ('SetupPacketFactoringCompany', @@rowcount);

-- d_SetupPacket -> SetupPacket
insert into dbo.SetupPacket ([EntityId], [Version], [LegalName], [DBAName], [Step], [PhysicalAddress], [PhysicalCity], [PhysicalStateId], [PhysicalZipCode], [PhysicalCountryId], [MailingCompanyLegalName], [MailingAddress], [MailingCity], [MailingStateId], [MailingZipCode], [MailingCountryId], [MailingEmail], [DunsNumber], [UseFactoringCompany], [FactoringCompanyId], [ConfidantContactId], [CorporateContactId], [SalesContactId], [DispatchContactId], [AfterHourContactId], [SalesSameAs], [DispatchSameAs], [AfterHourSameAs], [CVORNumber], [NIRNumber], [NSCNumber], [CountryServiceType], [AuthorizedToHaulElectronics], [HasReferBreakdown], [HasNonOwnedAuto], [HasActiveShipmentAtTimeOfReg], [AllowAcquirePolicyExclusions], [AgreementAgree], [AgreementDate], [Agreement_02Signature], [Agreement_02SignatureDate], [Agreement_02Date], [Agreement2_02Signature], [AutoSameAs], [CargoSameAs], [WorkersCompensationSameAs], [GeneralLiabilityInsuranceAgencyId], [AutoInsuranceAgencyId], [CargoInsuranceAgencyId], [WorkersCompensationInsuranceAgencyId], [WorkersCompensationSignature], [WorkersCompensationSignatureDate], [W9Name], [W9BusinessName], [W9CompanyType], [W9TaxClassification], [W9OtherTaxClassification], [W9ExemptPayeeCode], [W9FATCACode], [W9Address], [W9City], [W9StateId], [W9ZipCode], [W9NamePerson], [W9AccountNumber], [W9SocialSecurityNumber], [W9EmployerIdentificationNumber], [W9Agree], [W9AgreeDate], [W9Signature], [Step8Modes], [Step8Commodities], [TractorsCount], [SCACCode], [DriversCount], [TeamsCount], [OperatorsCount], [OwnerName], [OwnerPhone], [OwnerEmail], [HasMexico], [HasCanadian], [HasEmailCarrier], [CertificationSmartWay], [CertificationC_TPAT], [CertificationFAST], [CertificationTWIC], [CertificationCARB], [CertificationHazMatCertification], [CertificationSafetyPermit], [SafetyAgree], [LoadUrgency], [NumberOfUnits], [W8States], [Diversity1M_WBE], [Diversity1], [Diversity2], [Diversity2Other], [Diversity3Certified], [Diversity3], [Diversity3Other], [FileMC], [FileCOI], [EmailSent], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId])
select s.[EntityId], s.[Version], s.[LegalName], s.[DBAName], s.[Step], s.[PhysicalAddress], s.[PhysicalCity], s.[PhysicalStateId], s.[PhysicalZipCode], s.[PhysicalCountryId], s.[MailingCompanyLegalName], s.[MailingAddress], s.[MailingCity], s.[MailingStateId], s.[MailingZipCode], s.[MailingCountryId], s.[MailingEmail], s.[DunsNumber], s.[UseFactoringCompany], s.[FactoringCompanyId], s.[ConfidantContactId], s.[CorporateContactId], s.[SalesContactId], s.[DispatchContactId], s.[AfterHourContactId], s.[SalesSameAs], s.[DispatchSameAs], s.[AfterHourSameAs], s.[CVORNumber], s.[NIRNumber], s.[NSCNumber], s.[CountryServiceType], s.[AuthorizedToHaulElectronics], s.[HasReferBreakdown], s.[HasNonOwnedAuto], s.[HasActiveShipmentAtTimeOfReg], s.[AllowAcquirePolicyExclusions], s.[AgreementAgree], s.[AgreementDate], s.[Agreement_02Signature], s.[Agreement_02SignatureDate], s.[Agreement_02Date], s.[Agreement2_02Signature], s.[AutoSameAs], s.[CargoSameAs], s.[WorkersCompensationSameAs], s.[GeneralLiabilityInsuranceAgencyId], s.[AutoInsuranceAgencyId], s.[CargoInsuranceAgencyId], s.[WorkersCompensationInsuranceAgencyId], s.[WorkersCompensationSignature], s.[WorkersCompensationSignatureDate], s.[W9Name], s.[W9BusinessName], s.[W9CompanyType], s.[W9TaxClassification], s.[W9OtherTaxClassification], s.[W9ExemptPayeeCode], s.[W9FATCACode], s.[W9Address], s.[W9City], s.[W9StateId], s.[W9ZipCode], s.[W9NamePerson], s.[W9AccountNumber], s.[W9SocialSecurityNumber], s.[W9EmployerIdentificationNumber], s.[W9Agree], s.[W9AgreeDate], s.[W9Signature], s.[Step8Modes], s.[Step8Commodities], s.[TractorsCount], s.[SCACCode], s.[DriversCount], s.[TeamsCount], s.[OperatorsCount], s.[OwnerName], s.[OwnerPhone], s.[OwnerEmail], s.[HasMexico], s.[HasCanadian], s.[HasEmailCarrier], s.[CertificationSmartWay], s.[CertificationC_TPAT], s.[CertificationFAST], s.[CertificationTWIC], s.[CertificationCARB], s.[CertificationHazMatCertification], s.[CertificationSafetyPermit], s.[SafetyAgree], s.[LoadUrgency], s.[NumberOfUnits], s.[W8States], s.[Diversity1M_WBE], s.[Diversity1], s.[Diversity2], s.[Diversity2Other], s.[Diversity3Certified], s.[Diversity3], s.[Diversity3Other], s.[FileMC], s.[FileCOI], s.[EmailSent], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId]
from autocall.dbo.d_SetupPacket s
where s.CompanyId = @companyId;
insert into @n values ('SetupPacket', @@rowcount);

-- d_SetupPacketReference -> SetupPacketReference
insert into dbo.SetupPacketReference ([EntityId], [CreatedDate], [Contact], [Company], [Phone], [Email], [SetupPacketId])
select s.[EntityId], s.[CreatedDate], s.[Contact], s.[Company], s.[Phone], s.[Email], s.[SetupPacketId]
from autocall.dbo.d_SetupPacketReference s
where s.SetupPacketId in (select EntityId from #sp);
insert into @n values ('SetupPacketReference', @@rowcount);

-- d_DatCompany -> DatCompany
insert into dbo.DatCompany ([EntityId], [DispatchCompanyId], [McNumber], [DotNumber], [Name], [EntityType], [Contacts], [Phy_UpsStore], [Mai_UpsStore], [Phy_MailBox], [Mai_MailBox], [InsuranceExpiration], [InsuranceFile], [Comments], [Rating], [HyperlinkFile], [DoNotUse], [SetupPacketId], [SetupPacketEmailSent], [SetupPacketSent], [SetupPacketCompleted], [SetupPacketAccept], [SetupPacketFile], [W9File], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId])
select s.[EntityId], s.[ActualCompanyId], s.[McNumber], s.[DotNumber], s.[Name], s.[EntityType], s.[Contacts], s.[Phy_UpsStore], s.[Mai_UpsStore], s.[Phy_MailBox], s.[Mai_MailBox], s.[InsuranceExpiration], s.[InsuranceFile], s.[Comments], s.[Rating], s.[HyperlinkFile], s.[DoNotUse], s.[SetupPacketId], s.[SetupPacketEmailSent], s.[SetupPacketSent], s.[SetupPacketCompleted], s.[SetupPacketAccept], s.[SetupPacketFile], s.[W9File], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId]
from autocall.dbo.d_DatCompany s
where s.CompanyId = @companyId;
insert into @n values ('DatCompany', @@rowcount);

-- дубли контактов карриеров (как блок 1, решено 2026-11-23): из $values убираются только точные повторы, остаётся первый
if object_id('tempdb..#contacts') is not null drop table #contacts;
select c.EntityId, cast(j.[key] as int) as pos, j.[value],
       row_number() over (partition by c.EntityId, json_value(j.[value], '$."$type"'), json_value(j.[value], '$.Phone'),
                          json_value(j.[value], '$.Ext'), json_value(j.[value], '$.Email'), ltrim(rtrim(json_value(j.[value], '$.Contact')))
                          order by cast(j.[key] as int)) as rn
into #contacts
from dbo.DatCompany c
cross apply openjson(c.Contacts, '$."$values"') j
where c.CompanyId = @companyId and isjson(c.Contacts) = 1;

update c set Contacts = '{"$type":"' + json_value(c.Contacts, '$."$type"') + '","$values":[' + k.[values] + ']}'
from dbo.DatCompany c
join (select EntityId, string_agg(case when rn = 1 then [value] end, ',') within group (order by pos) as [values]
      from #contacts group by EntityId having max(rn) > 1) k on k.EntityId = c.EntityId;
insert into @n values ('DatCompany: contacts deduplicated', @@rowcount);

drop table #contacts;

-- d_DatDriver -> DatDriver
insert into dbo.DatDriver ([EntityId], [UserId], [Name], [TruckNumber], [TrailerNumber], [ContactPhone], [Comments], [CarrierViewId], [CarrierViewLoadId], [CarrierViewLink], [CarrierViewLastUpdatedDate], [CarrierViewStatus], [CarrierViewStatusesJson], [CarrierViewLate], [CarrierViewPickupId], [CarrierViewDeliveryId], [CarrierViewPickupComment], [CarrierViewDeliveryComment], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId], [CurrentLatitude], [CurrentLongitude])
select s.[EntityId], s.[UserId], s.[Name], s.[TruckNumber], s.[TrailerNumber], s.[ContactPhone], s.[Comments], s.[CarrierViewId], s.[CarrierViewLoadId], s.[CarrierViewLink], s.[CarrierViewLastUpdatedDate], s.[CarrierViewStatus], s.[CarrierViewStatusesJson], s.[CarrierViewLate], s.[CarrierViewPickupId], s.[CarrierViewDeliveryId], s.[CarrierViewPickupComment], s.[CarrierViewDeliveryComment], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId], s.CurrentLocation.Lat, s.CurrentLocation.Long
from autocall.dbo.d_DatDriver s
where s.CompanyId = @companyId;
insert into @n values ('DatDriver', @@rowcount);

-- d_Trailer -> Trailer (после Yard)
insert into dbo.Trailer ([EntityId], [Number], [Type], [AnnualInspection_File], [AnnualInspection_Expiration], [Registration_File], [Maintenance_File], [Maintenance_Expiration], [SchemeFile], [OriginSchemeFile], [SchemeDate], [BnsfOwner], [BnsfShipper], [BnsfUnit], [BnsfLoadEmptyStatus], [BnsfCurrentLocation], [BnsfEventCode], [BnsfEventDate], [BnsfETA_Deramp], [BnsfOrigin], [BnsfDestination], [BnsfBeyondGoalHours], [BnsfTimeDeramp], [BnsfTimeNotify], [BnsfFinalTrainArrival], [BnsfGoalDate], [BnsfNextevent], [BnsfPickUpNumber], [BnsfStorageDay], [BnsfTrain], [BnsfTrucker], [BnsfWaybillDate], [BnsfRateAuthority], [BnsfAmountDue], [BnsfDueDate], [BnsfWaybillNumber], [BnsfBillNumber], [BnsfAdjustments], [History], [YardId], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId], [CurrentLatitude], [CurrentLongitude])
select s.[EntityId], s.[Number], s.[Type], s.[AnnualInspection_File], s.[AnnualInspection_Expiration], s.[Registration_File], s.[Maintenance_File], s.[Maintenance_Expiration], s.[SchemeFile], s.[OriginSchemeFile], s.[SchemeDate], s.[BnsfOwner], s.[BnsfShipper], s.[BnsfUnit], s.[BnsfLoadEmptyStatus], s.[BnsfCurrentLocation], s.[BnsfEventCode], s.[BnsfEventDate], s.[BnsfETA_Deramp], s.[BnsfOrigin], s.[BnsfDestination], s.[BnsfBeyondGoalHours], s.[BnsfTimeDeramp], s.[BnsfTimeNotify], s.[BnsfFinalTrainArrival], s.[BnsfGoalDate], s.[BnsfNextevent], s.[BnsfPickUpNumber], s.[BnsfStorageDay], s.[BnsfTrain], s.[BnsfTrucker], s.[BnsfWaybillDate], s.[BnsfRateAuthority], s.[BnsfAmountDue], s.[BnsfDueDate], s.[BnsfWaybillNumber], s.[BnsfBillNumber], s.[BnsfAdjustments], s.[History], s.[YardId], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId], s.CurrentLocation.Lat, s.CurrentLocation.Long
from autocall.dbo.d_Trailer s
where s.CompanyId = @companyId;
insert into @n values ('Trailer', @@rowcount);

-- d_Truck -> Truck (после Trailer)
insert into dbo.Truck ([EntityId], [Number], [TrailerId], [AnnualInspection_File], [AnnualInspection_Expiration], [Registration_File], [Registration_Expiration], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId], [CurrentLatitude], [CurrentLongitude])
select s.[EntityId], s.[Number], s.[TrailerId], s.[AnnualInspection_File], s.[AnnualInspection_Expiration], s.[Registration_File], s.[Registration_Expiration], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId], s.CurrentLocation.Lat, s.CurrentLocation.Long
from autocall.dbo.d_Truck s
where s.CompanyId = @companyId;
insert into @n values ('Truck', @@rowcount);

-- d_Driver -> Driver (после Truck): CurrentLoadId — после грузов (Driver.CurrentLoadId -> Load, Load.HistoryDriverId -> Driver)
insert into dbo.Driver ([EntityId], [TruckId], [CurrentLoadId], [DriverStatus], [CarrierViewId], [CarrierViewLastUpdatedDate], [Name], [Email], [Phone], [THE_APPLICATION_OF_EMPLOYMENT_File], [MVR_File], [MEDICAL_CARD_File], [CDL_File], [DOT_INSPECTIONS_File], [BACKGROUND_File], [DRUG_TEST_File], [RANDOM_DRUG_TEST_File], [ACH_File], [W9_File], [MVR_Expiration], [MEDICAL_CARD_Expiration], [CDL_Expiration], [ACH_Expiration], [W9_Expiration], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId], [CurrentLatitude], [CurrentLongitude])
select s.[EntityId], s.[TruckId], null, s.[DriverStatus], s.[CarrierViewId], s.[CarrierViewLastUpdatedDate], s.[Name], s.[Email], s.[Phone], s.[THE_APPLICATION_OF_EMPLOYMENT_File], s.[MVR_File], s.[MEDICAL_CARD_File], s.[CDL_File], s.[DOT_INSPECTIONS_File], s.[BACKGROUND_File], s.[DRUG_TEST_File], s.[RANDOM_DRUG_TEST_File], s.[ACH_File], s.[W9_File], s.[MVR_Expiration], s.[MEDICAL_CARD_Expiration], s.[CDL_Expiration], s.[ACH_Expiration], s.[W9_Expiration], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId], s.CurrentLocation.Lat, s.CurrentLocation.Long
from autocall.dbo.d_Driver s
where s.CompanyId = @companyId;
insert into @n values ('Driver', @@rowcount);

-- d_Defect -> Defect (после Trailer, Truck, DefectRepair)
insert into dbo.Defect ([EntityId], [CompanyId], [TrailerId], [TruckId], [RepairId], [DefectId], [Description], [ServiceNeeded], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted])
select s.[EntityId], s.[CompanyId], s.[TrailerId], s.[TruckId], s.[RepairId], s.[DefectId], s.[Description], s.[ServiceNeeded], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted]
from autocall.dbo.d_Defect s
where s.CompanyId = @companyId;
insert into @n values ('Defect', @@rowcount);

-- d_Load -> Load; ссылки на DatCompany, Shipper/Receiver и DispatchCompany, которых нет в autodispatch (чужая компания), обнуляются — как блок 6
insert into dbo.Load ([EntityId], [Index], [IndexExtra], [IndexPrefix], [DispatchCompanyId], [TrackerId], [CarrierViewPhone], [CarrierViewLink], [CarrierViewLastUpdatedDate], [CarrierViewStatus], [CarrierViewStatusesJson], [CarrierViewLate], [CarrierViewPickupId], [CarrierViewDeliveryId], [CarrierViewPickupComment], [CarrierViewDeliveryComment], [RecordId], [BOLNumber], [DestinationWarehouseId], [WarehouseId], [TrailerId], [DatCompanyId], [DatDriverId], [HistoryDriverId], [HistoryTruckId], [HistoryTrailerId], [HistoryAssignedTrailerId], [HistoryWarehouseId], [HistoryDatCompanyId], [HistoryDatDriverId], [OriginCity], [DestinationCity], [CurrentOriginUtcOffset], [CurrentDestinationUtcOffset], [OriginAddress], [DestinationAddress], [OriginLatitude], [OriginLongitude], [DestinationLatitude], [DestinationLongitude], [Distance], [Comments], [Comments2], [Consolidation], [Equipment], [PalletType], [Weight], [Length], [Pallets], [Spots], [WeightType], [Commodity], [PickupFrom], [PickupTo], [DeliveryFrom], [DeliveryTo], [ReceiverId], [ShipperId], [PickupNumber], [DeliveryNumber], [BookedDate], [BoardChanged], [CarrierViewTracking], [LineHaul], [DatRate], [Expenses], [Gains], [Currency], [QuikPay], [LoadType], [ShowPickupAddress], [Background], [Foreground], [DivideType], [ContainerType], [ParentId], [ShipmentId], [HistoryShipmentId], [TrailerType], [Temperature], [Layout], [BindDate], [AssignedTrailerDate], [Status], [CustomStatusId], [LastStatusChangedDate], [LastRateChanged], [WasAtPickup], [WasAtDelivery], [PickupOrder], [DeliveryOrder], [Board], [DatBrokerId], [CustomerId], [BOLFile], [BOLDate], [PODFile], [PODDate], [LumperFile], [LumperDate], [PaperworkFile], [PaperworkDate], [InvoiceNumber], [InvoiceFile], [InvoiceDate], [EmailInvoiceSentDate], [EmailInvoiceSent], [CheckNumber], [CheckFile], [CheckDate], [OldOrderId], [ConfirmationDate], [ConfirmationFile], [EmailConfirmationSentDate], [ConfirmedDate], [ConfirmedFile], [TrailerSchemeDate], [TrailerSchemeFile], [TrailerSchemeId], [EmailConfirmationSent], [PhotoFile], [Payout], [NewScheduledAppointment], [Submited], [SendSms], [DeliveredDate], [CreatedDate], [CreatedById], [LastModifiedDate], [LastModifiedById], [IsDeleted], [HistoryId], [CompanyId], [CurrentLatitude], [CurrentLongitude])
select s.[EntityId], s.[Index], s.[IndexExtra], s.[IndexPrefix],
    case when exists (select 1 from dbo.DispatchCompany x where x.EntityId = s.ActualCompanyId) then s.ActualCompanyId end,
    s.[TrackerId], s.[CarrierViewPhone], s.[CarrierViewLink], s.[CarrierViewLastUpdatedDate], s.[CarrierViewStatus], s.[CarrierViewStatusesJson], s.[CarrierViewLate], s.[CarrierViewPickupId], s.[CarrierViewDeliveryId], s.[CarrierViewPickupComment], s.[CarrierViewDeliveryComment], s.[RecordId], s.[BOLNumber], s.[DestinationWarehouseId], s.[WarehouseId], s.[TrailerId],
    case when exists (select 1 from dbo.DatCompany x where x.EntityId = s.DatCompanyId) then s.DatCompanyId end,
    s.[DatDriverId], s.[HistoryDriverId], s.[HistoryTruckId], s.[HistoryTrailerId], s.[HistoryAssignedTrailerId], s.[HistoryWarehouseId], s.[HistoryDatCompanyId], s.[HistoryDatDriverId], s.[OriginCity], s.[DestinationCity], s.[CurrentOriginUtcOffset], s.[CurrentDestinationUtcOffset], s.[OriginAddress], s.[DestinationAddress], s.OriginLocation.Lat, s.OriginLocation.Long, s.DestinationLocation.Lat, s.DestinationLocation.Long, s.[Distance], s.[Comments], s.[Comments2], s.[Consolidation], s.[Equipment], s.[PalletType], s.[Weight], s.[Length], s.[Pallets], s.[Spots], s.[WeightType], s.[Commodity], s.[PickupFrom], s.[PickupTo], s.[DeliveryFrom], s.[DeliveryTo],
    case when exists (select 1 from dbo.ShipperReceiverCompany x where x.EntityId = s.ReceiverId) then s.ReceiverId end,
    case when exists (select 1 from dbo.ShipperReceiverCompany x where x.EntityId = s.ShipperId) then s.ShipperId end,
    s.[PickupNumber], s.[DeliveryNumber], s.[BookedDate], s.[BoardChanged], s.[CarrierViewTracking], s.[LineHaul], s.[DatRate], s.[Expenses], s.[Gains], s.[Currency], s.[QuikPay], s.[LoadType], s.[ShowPickupAddress], s.[Background], s.[Foreground], s.[DivideType], s.[ContainerType], s.[ParentId], s.[ShipmentId], s.[HistoryShipmentId], s.[TrailerType], s.[Temperature], s.[Layout], s.[BindDate], s.[AssignedTrailerDate], s.[Status], s.[CustomStatusId], s.[LastStatusChangedDate], s.[LastRateChanged], s.[WasAtPickup], s.[WasAtDelivery], s.[PickupOrder], s.[DeliveryOrder], s.[Board], s.[DatBrokerId], s.[CustomerId], s.[BOLFile], s.[BOLDate], s.[PODFile], s.[PODDate], s.[LumperFile], s.[LumperDate], s.[PaperworkFile], s.[PaperworkDate], s.[InvoiceNumber], s.[InvoiceFile], s.[InvoiceDate], s.[EmailInvoiceSentDate], s.[EmailInvoiceSent], s.[CheckNumber], s.[CheckFile], s.[CheckDate], s.[OldOrderId], s.[ConfirmationDate], s.[ConfirmationFile], s.[EmailConfirmationSentDate], s.[ConfirmedDate], s.[ConfirmedFile], s.[TrailerSchemeDate], s.[TrailerSchemeFile], s.[TrailerSchemeId], s.[EmailConfirmationSent], s.[PhotoFile], s.[Payout], s.[NewScheduledAppointment], s.[Submited], s.[SendSms], s.[DeliveredDate], s.[CreatedDate], s.[CreatedById], s.[LastModifiedDate], s.[LastModifiedById], s.[IsDeleted], s.[HistoryId], s.[CompanyId], s.CurrentLocation.Lat, s.CurrentLocation.Long
from autocall.dbo.d_Load s
where s.CompanyId = @companyId;
insert into @n values ('Load', @@rowcount);

update d set CurrentLoadId = s.CurrentLoadId
from dbo.Driver d
join autocall.dbo.d_Driver s on s.EntityId = d.EntityId
where d.CompanyId = @companyId and s.CurrentLoadId is not null;
insert into @n values ('Driver: CurrentLoadId set', @@rowcount);

-- история положений (как блок 2): Trailer -> Truck -> Driver, DatDriver, Load
set identity_insert dbo.HistoryLocationTrailer on;
insert into dbo.HistoryLocationTrailer ([Id], [TrailerId], [EventId], [HistoryId], [CreatedDate], [CreatedById], [Latitude], [Longitude])
select s.[Id], s.[TrailerId], s.[EventId], s.[HistoryId], s.[CreatedDate], s.[CreatedById], s.Location.Lat, s.Location.Long
from autocall.dbo.d_HistoryLocationTrailer s
where s.TrailerId in (select EntityId from autocall.dbo.d_Trailer where CompanyId = @companyId);
insert into @n values ('HistoryLocationTrailer', @@rowcount);
set identity_insert dbo.HistoryLocationTrailer off;

set identity_insert dbo.HistoryLocationTruck on;
insert into dbo.HistoryLocationTruck ([Id], [TruckId], [HistoryLocationTrailerId], [EventId], [HistoryId], [CreatedDate], [CreatedById], [Latitude], [Longitude])
select s.[Id], s.[TruckId], s.[HistoryLocationTrailerId], s.[EventId], s.[HistoryId], s.[CreatedDate], s.[CreatedById], s.Location.Lat, s.Location.Long
from autocall.dbo.d_HistoryLocationTruck s
where s.TruckId in (select EntityId from autocall.dbo.d_Truck where CompanyId = @companyId);
insert into @n values ('HistoryLocationTruck', @@rowcount);
set identity_insert dbo.HistoryLocationTruck off;

set identity_insert dbo.HistoryLocationDriver on;
insert into dbo.HistoryLocationDriver ([Id], [DriverId], [HistoryLocationTruckId], [EventId], [HistoryId], [CreatedDate], [CreatedById], [Latitude], [Longitude])
select s.[Id], s.[DriverId], s.[HistoryLocationTruckId], s.[EventId], s.[HistoryId], s.[CreatedDate], s.[CreatedById], s.Location.Lat, s.Location.Long
from autocall.dbo.d_HistoryLocationDriver s
where s.DriverId in (select EntityId from autocall.dbo.d_Driver where CompanyId = @companyId);
insert into @n values ('HistoryLocationDriver', @@rowcount);
set identity_insert dbo.HistoryLocationDriver off;

set identity_insert dbo.HistoryLocationDatDriver on;
insert into dbo.HistoryLocationDatDriver ([Id], [DatDriverId], [EventId], [HistoryId], [CreatedDate], [CreatedById], [Latitude], [Longitude])
select s.[Id], s.[DatDriverId], s.[EventId], s.[HistoryId], s.[CreatedDate], s.[CreatedById], s.Location.Lat, s.Location.Long
from autocall.dbo.d_HistoryLocationDatDriver s
where s.DatDriverId in (select EntityId from autocall.dbo.d_DatDriver where CompanyId = @companyId);
insert into @n values ('HistoryLocationDatDriver', @@rowcount);
set identity_insert dbo.HistoryLocationDatDriver off;

-- положение груза может ссылаться на положение трейлера или DAT-водителя другой компании (у Speed Freight — 10 записей 2023-06-14 на трейлер
-- BEST AMERICAN, она перенесена); если такой строки в autodispatch нет — ссылка обнуляется
set identity_insert dbo.HistoryLocationLoad on;
insert into dbo.HistoryLocationLoad ([Id], [LoadId], [HistoryLocationTrailerId], [HistoryLocationDatDriverId], [HistoryDatCompanyId], [HistoryShipmentId], [HistoryWarehouseId], [EventId], [HistoryId], [CreatedDate], [CreatedById], [Latitude], [Longitude])
select s.[Id], s.[LoadId],
    case when exists (select 1 from dbo.HistoryLocationTrailer x where x.Id = s.HistoryLocationTrailerId) then s.HistoryLocationTrailerId end,
    case when exists (select 1 from dbo.HistoryLocationDatDriver x where x.Id = s.HistoryLocationDatDriverId) then s.HistoryLocationDatDriverId end,
    s.[HistoryDatCompanyId], s.[HistoryShipmentId], s.[HistoryWarehouseId], s.[EventId], s.[HistoryId], s.[CreatedDate], s.[CreatedById], s.Location.Lat, s.Location.Long
from autocall.dbo.d_HistoryLocationLoad s
where s.LoadId in (select EntityId from autocall.dbo.d_Load where CompanyId = @companyId);
insert into @n values ('HistoryLocationLoad', @@rowcount);
set identity_insert dbo.HistoryLocationLoad off;

-- события (как блок 4): HistoryId среди перенесённых снимков или пусто
set identity_insert dbo.Event on;
insert into dbo.Event ([Id], [CompanyId], [CreatedDate], [Type], [HistoryId])
select e.[Id], e.[CompanyId], e.[CreatedDate], e.[Type], e.[HistoryId]
from autocall.dbo.d_Event e
where e.CompanyId = @companyId
  and (e.HistoryId is null or e.HistoryId in (select Id from #keep));
insert into @n values ('Event', @@rowcount);
set identity_insert dbo.Event off;

-- пользователи и роли (как блок 0.4)
insert into dbo.IdentityUsers (Id, CompanyId, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash, SecurityStamp,
    ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnd, LockoutEnabled, AccessFailedCount, TimeZoneId,
    CreatedDateTime, ModifiedDateTime, CreatedId, ModifiedId, IsDeleted, Signature, SipLogin, SipPassword)
select u.Id, u.CompanyId, u.UserName, upper(u.UserName), u.Email, upper(u.Email), 1, u.PasswordHash, u.SecurityStamp,
    lower(convert(varchar(36), newid())), u.PhoneNumber, 0, 0, u.LockoutEndDateUtc, u.LockoutEnabled, 0, 'UTC',
    u.CreatedDate, u.LastModifiedDate, @systemUserId, @systemUserId, 0, u.Signature, u.SipLogin, u.SipPassword
from #user u;
insert into @n values ('IdentityUsers', @@rowcount);

insert into dbo.IdentityUserRoles (UserId, RoleId)
select distinct u.Id, r.RoleId
from #user u join #role r on r.LegacyUserId = u.Id;
insert into @n values ('IdentityUserRoles', @@rowcount);

-- настройки App: секции UserSetting, только dispatch (как блок 0.5)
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
from #user u
join autocall.dbo.Settings s on s.UserId = u.Id
cross apply openjson(cast(decompress(s.Binary) as nvarchar(max))) j
where j.type <> 0
  and j.[key] in ('BoardsSettings2', 'FiltersColumns', 'DefaultLoadSettings', 'DatCompaniesDialogGridView',
      'EquipmentsDialogGridViewDrivers', 'EquipmentsDialogGridViewTrucks', 'EquipmentsDialogGridViewTrailers',
      'EquipmentsDialogGridViewWarehouses', 'EquipmentsDialogGridViewYards',
      'SelectedCarrierCompany', 'SelectedBrokerCompany', 'ScanEmail', 'ScanBW', 'ScanADF', 'SearchTrailerWarehouseMode', 'CallServiceSettings');
insert into @n values ('UserSetting', @@rowcount);

-------- 5. итог --------
select case when @commit = 1 then 'COMMIT' else 'DRY RUN — rollback' end as [mode];
select [table], [rows] from @n;
select u.Email, u.UserName, (select string_agg(r.RoleName, ', ') from #role r where r.LegacyUserId = u.Id) as Roles,
       (select count(*) from dbo.UserSetting us where us.UserId = u.Id) as SettingSections
from #user u
order by u.Email;

if @commit = 1 commit tran; else rollback tran;
