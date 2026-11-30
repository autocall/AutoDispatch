# Даты изменения документов V1 для восстановления на хосте (Scripts/apply-files-mtime.sh): FileZilla залила E:\Files без
# «Preserve timestamps» — у копии в /home/safer/temp дата изменения = дата заливки, а App показывает именно её (audit C4).
# AI/wiki/data-migration.md «Файлы». Запускать на сервере V1 (PowerShell 3+); результат залить FileZilla на хост.
#
# Строка списка: "время изменения UTC, секунды Unix<TAB>размер<TAB>путь от корня через /" (путь последним — табуляция в имени не ломает
# разбор), UTF-8 без BOM, концы строк LF.
#   powershell -ExecutionPolicy Bypass -File export-files-mtime.ps1 -Root E:\Files -Out D:\files-mtime.txt
param(
    [string]$Root = 'E:\Files',
    [string]$Out = 'D:\files-mtime.txt'
)
$ErrorActionPreference = 'Stop'

$rootPath = (Resolve-Path $Root).Path.TrimEnd('\')
$epoch = New-Object DateTime(1970, 1, 1, 0, 0, 0, [DateTimeKind]::Utc)
$writer = New-Object System.IO.StreamWriter($Out, $false, (New-Object System.Text.UTF8Encoding($false)))
$writer.NewLine = "`n"
$count = 0
try {
    $files = (New-Object System.IO.DirectoryInfo($rootPath)).EnumerateFiles('*', [System.IO.SearchOption]::AllDirectories)
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($rootPath.Length + 1).Replace('\', '/')
        $seconds = [long][Math]::Floor(($file.LastWriteTimeUtc - $epoch).TotalSeconds)
        $writer.WriteLine("$seconds`t$($file.Length)`t$relative")
        $count++
        if ($count % 100000 -eq 0) {
            Write-Host "$count files"
        }
    }
} finally {
    $writer.Dispose()
}
Write-Host "Done: $count files -> $Out"
