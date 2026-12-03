-- Доступ read-only логина MCP (ClaudeReadonly) к autodispatch_log: таблицы Log (Serilog), Metric, UserLogin, UserActivity.
-- Запрос через query: select ... from autodispatch_log.dbo.Log. Выполнять на db.myautocall.net. Как AutoCall V3 «grant readonly autocall_v3_log.sql».
use autodispatch_log;
if database_principal_id('ClaudeReadonly') is null begin
    create user ClaudeReadonly for login ClaudeReadonly;
end;
alter role db_datareader add member ClaudeReadonly;
alter role db_denydatawriter add member ClaudeReadonly;
