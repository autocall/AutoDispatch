# Документы dispatch V1 (E:\Files\{EntityId}) -> /home/autodispatch/files на хосте Ubuntu (volume /files контейнера autodispatch.web).
# AI/wiki/data-migration.md «Файлы». Приём из AutoCallV3 Scripts/publish-autocall-app.ps1: tar | ssh через cmd (rsync на Windows нет,
# PowerShell 5.1 портит бинарный pipe). Файлы V1 после записи не меняются, поэтому синхронизируется список, а не содержимое.
#
# Где запускать: на машине, которая видит каталог файлов V1 (сервер V1 — E:\Files, или UNC-путь), с tar.exe и ssh.exe в PATH
# (есть в Windows 10 1803+ / Server 2019+) и ключом SSH к root@67.220.74.190 (как для docker context ububuilder).
# На Server 2016 и старше их нет: портативные bsdtar (libarchive) и Win32-OpenSSH — параметры -Tar и -Ssh; или запуск с другой машины
# с -Source \сервер$iles (ai/wiki/data-migration.md «Файлы»).
#
# dirs.txt — список каталогов, блок 5 DataBase/migrate from autocall dispatch.sql (по перенесённым строкам autodispatch, Guid в нижнем регистре):
#   sqlcmd -S db.myautocall.net -d autodispatch -E -h -1 -W -i dirs.sql -o dirs.txt    (dirs.sql — select блока 5)
# или в SSMS «Results to File». Пересоздавать после каждого догона БД.
#
# Режимы:
#   Full — первичная заливка пачками по -BatchSize каталогов; уже залитые пачки пишутся в sync-done.txt рядом с dirs.txt,
#          повторный запуск продолжает с места обрыва. Время — по каналу: 147 ГБ при 100 Мбит ≈ 4 ч, при 20 Мбит ≈ сутки.
#   Diff — досинк: список файлов с обеих сторон, разница -> один tar. С -DeleteExtra удаляет на хосте файлы, которых нет в V1
#          (удалённые в V1 после заливки и созданные новым сервером при проверке этапа 7) — без него только пишет их в sync-extra.txt.
#
#   .\sync-dispatch-files.ps1 -DirsFile D:\sync\dirs.txt -Mode Full
#   .\sync-dispatch-files.ps1 -DirsFile D:\sync\dirs.txt -Mode Diff [-DeleteExtra]

param(
    [Parameter(Mandatory = $true)][string]$DirsFile,
    [ValidateSet("Full", "Diff")][string]$Mode = "Full",
    [string]$Source = "E:\Files",
    [string]$SshHost = "root@67.220.74.190",
    [string]$Target = "/home/autodispatch/files",
    [string]$Tar = "tar",                  # путь к tar.exe (bsdtar), если его нет в PATH; без пробелов (cmd /c)
    [string]$Ssh = "ssh",                  # путь к ssh.exe (Win32-OpenSSH), если его нет в PATH; без пробелов
    [int]$BatchSize = 2000,
    [switch]$DeleteExtra
)

$ErrorActionPreference = "Stop"
$utf8 = New-Object System.Text.UTF8Encoding $false     # списки для tar -T и ssh — UTF-8 без BOM
$workDir = Split-Path -Parent (Resolve-Path $DirsFile)

# каталоги из списка, которые есть на диске (у части сущностей файлов нет); имя — как в списке (нижний регистр: на Linux регистр важен,
# NTFS регистр не различает, tar кладёт в архив имя из списка)
$dirs = Get-Content $DirsFile | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ -match '^[0-9a-f-]{36}$' } | Sort-Object -Unique
$existing = @($dirs | Where-Object { Test-Path -LiteralPath (Join-Path $Source $_) -PathType Container })
Write-Host "dirs in list: $($dirs.Count), on disk: $($existing.Count)"

function Send-List([string]$listFile) {
    cmd /c "$Tar -C ""$Source"" -cf - -T ""$listFile"" | $Ssh $SshHost ""mkdir -p $Target && tar -C $Target -xf -"""
    if ($LASTEXITCODE -ne 0) { throw "tar | ssh failed ($LASTEXITCODE), list $listFile" }
}

if ($Mode -eq "Full") {
    $doneFile = Join-Path $workDir "sync-done.txt"
    $done = New-Object 'System.Collections.Generic.HashSet[string]'
    if (Test-Path $doneFile) { Get-Content $doneFile | ForEach-Object { [void]$done.Add($_) } }
    $todo = @($existing | Where-Object { -not $done.Contains($_) })
    Write-Host "already synced: $($done.Count), to sync: $($todo.Count)"

    $listFile = Join-Path $workDir "sync-batch.txt"
    for ($i = 0; $i -lt $todo.Count; $i += $BatchSize) {
        $batch = $todo[$i..([Math]::Min($i + $BatchSize, $todo.Count) - 1)]
        [IO.File]::WriteAllLines($listFile, [string[]]$batch, $utf8)
        $sw = [Diagnostics.Stopwatch]::StartNew()
        Send-List $listFile
        [IO.File]::AppendAllLines($doneFile, [string[]]$batch, $utf8)
        Write-Host ("batch {0}-{1} of {2}: {3:n0} s" -f ($i + 1), ($i + $batch.Count), $todo.Count, $sw.Elapsed.TotalSeconds)
    }
    Write-Host "Full done. Next: -Mode Diff in the switch window (after DB catch-up and new dirs.txt)"
    return
}

# --- Diff ---
$remoteFile = Join-Path $workDir "sync-remote.txt"
cmd /c "$Ssh $SshHost ""cd $Target && find . -type f"" > ""$remoteFile"""
if ($LASTEXITCODE -ne 0) { throw "remote list failed ($LASTEXITCODE)" }
$remote = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
[IO.File]::ReadAllLines($remoteFile, $utf8) | Where-Object { $_.StartsWith("./") } | ForEach-Object { [void]$remote.Add($_.Substring(2)) }   # "./dir/file" -> "dir/file"

$local = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach ($d in $existing) {
    $root = Join-Path $Source $d
    Get-ChildItem -LiteralPath $root -Recurse -File -Force | ForEach-Object {
        [void]$local.Add($d + ($_.FullName.Substring($root.Length) -replace '\\', '/'))
    }
}
$missing = @($local | Where-Object { -not $remote.Contains($_) })
$listedDirs = New-Object 'System.Collections.Generic.HashSet[string]' (, [string[]]$dirs)
$extra = @($remote | Where-Object { -not $local.Contains($_) -and $listedDirs.Contains($_.Split('/')[0]) })
Write-Host "local files: $($local.Count), remote: $($remote.Count), to copy: $($missing.Count), extra on host: $($extra.Count)"

if ($missing.Count -gt 0) {
    $listFile = Join-Path $workDir "sync-diff.txt"
    [IO.File]::WriteAllLines($listFile, [string[]]$missing, $utf8)
    Send-List $listFile
    Write-Host "copied $($missing.Count) files"
}

if ($extra.Count -gt 0) {
    $extraFile = Join-Path $workDir "sync-extra.txt"
    [IO.File]::WriteAllLines($extraFile, [string[]]$extra, $utf8)
    if ($DeleteExtra) {
        cmd /c "$Ssh $SshHost ""cd $Target && xargs -d '\n' rm -f --"" < ""$extraFile"""
        if ($LASTEXITCODE -ne 0) { throw "remote delete failed ($LASTEXITCODE)" }
        Write-Host "deleted $($extra.Count) files on host"
    } else {
        Write-Host "extra files listed in $extraFile (not deleted; -DeleteExtra to delete)"
    }
}
