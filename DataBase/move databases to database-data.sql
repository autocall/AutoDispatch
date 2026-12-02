-- Перенос файлов всех не системных баз из /var/opt/mssql/data в /database/data (db.myautocall.net, 2026-12-02).
-- Выполнять под sa по шагам, выделяя блок. Между шагами 2 и 3 — команды shell, которые выдаст шаг 2.
-- Базы на время переноса OFFLINE (включая autocall — V1 стоит).

-- Шаг 1. Что будет перенесено и сколько места нужно на /database (сравнить с `df -h /database`).
select db_name(database_id) as db, name, type_desc, physical_name, size / 128 as size_mb
from sys.master_files
where database_id > 4 and physical_name like '/var/opt/mssql/data/%'
order by db, file_id;

select sum(size) / 128 / 1024 as total_gb
from sys.master_files
where database_id > 4 and physical_name like '/var/opt/mssql/data/%';

-- Базы, которые уже не ONLINE: шаг 3 включит все OFFLINE — если здесь что-то есть, сказать до шага 2.
select name, state_desc from sys.databases where database_id > 4 and state_desc <> 'ONLINE';

-- Шаг 2. OFFLINE + новый путь в каталоге. Результат — команды shell: скопировать и выполнить на сервере.
declare @moves table (db sysname, name sysname, old_path nvarchar(260), new_path nvarchar(260));
insert @moves
select db_name(database_id), name, physical_name,
       '/database/data/' + right(physical_name, charindex('/', reverse(physical_name)) - 1)
from sys.master_files
where database_id > 4 and physical_name like '/var/opt/mssql/data/%';

declare @db sysname, @sql nvarchar(max);
declare c cursor local fast_forward for select distinct db from @moves;
open c;
fetch next from c into @db;
while @@fetch_status = 0
begin
    set @sql = 'alter database ' + quotename(@db) + ' set offline with rollback immediate;';
    select @sql += char(10) + 'alter database ' + quotename(@db) + ' modify file (name = ' + quotename(name)
                 + ', filename = ''' + new_path + ''');'
    from @moves where db = @db;
    print @sql;
    exec (@sql);
    fetch next from c into @db;
end;
close c;

select 'sudo mv -v ''' + old_path + ''' ''' + new_path + '''' as shell from @moves
union all
select 'sudo chown mssql:mssql /database/data/*';

-- Шаг 3. После mv — ONLINE.
declare @db3 sysname, @sql3 nvarchar(max);
declare c3 cursor local fast_forward for
    select name from sys.databases where database_id > 4 and state_desc = 'OFFLINE';
open c3;
fetch next from c3 into @db3;
while @@fetch_status = 0
begin
    set @sql3 = 'alter database ' + quotename(@db3) + ' set online;';
    print @sql3;
    exec (@sql3);
    fetch next from c3 into @db3;
end;
close c3;

-- Шаг 4. Проверка: все ONLINE, ни одного файла не системной базы в /var/opt/mssql/data.
select name, state_desc from sys.databases order by name;
select db_name(database_id) as db, physical_name from sys.master_files where database_id > 4 and physical_name not like '/database/data/%';
exec xp_fixeddrives;
