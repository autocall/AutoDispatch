# Досинк документов V1 → новый хост 3.147.173.23 (AI/wiki/aws-host.md «Документы: перенос на новый хост», шаг 6).
# Собирает в -Out копию файлов E:\Files, изменённых с -Since (дата начала прошлой заливки), плюс файлы из -ListFile (пути от корня
# через /): 721 файл первой заливки, которые FileZilla передала в текстовом режиме (CRLF → LF, размер другой, дата старая — по дате
# их не найти). Структура каталогов и время изменения сохраняются (App показывает дату документа по времени изменения, audit C4).
# Запускать на сервере V1 (PowerShell 3+); потом FileZilla: содержимое -Out → /home/ubuntu/files-delta на новом хосте.
#   powershell -ExecutionPolicy Bypass -File collect-files-delta.ps1 -Since 2026-11-19 -ListFile D:\files-size-differs.txt
param(
    [string]$Root = 'E:\Files',
    [string]$Out = 'D:\files-delta',
    [Parameter(Mandatory = $true)][datetime]$Since,
    [string]$ListFile = ''
)
$ErrorActionPreference = 'Stop'

$rootPath = (Resolve-Path $Root).Path.TrimEnd('\')
$list = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
if ($ListFile -ne '') {
    foreach ($line in [System.IO.File]::ReadAllLines($ListFile)) {
        if ($line.Trim() -ne '') {
            [void]$list.Add($line.Trim().Replace('/', '\'))
        }
    }
}

$count = 0
$bytes = 0
$fromList = 0
$files = (New-Object System.IO.DirectoryInfo($rootPath)).EnumerateFiles('*', [System.IO.SearchOption]::AllDirectories)
foreach ($file in $files) {
    $relative = $file.FullName.Substring($rootPath.Length + 1)
    $inList = $list.Contains($relative)
    if ($file.LastWriteTime -lt $Since -and -not $inList) {
        continue
    }
    $target = Join-Path $Out $relative
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($target))
    [System.IO.File]::Copy($file.FullName, $target, $true)
    [System.IO.File]::SetLastWriteTimeUtc($target, $file.LastWriteTimeUtc)
    $count++
    $bytes += $file.Length
    if ($inList) {
        $fromList++
    }
}
Write-Host ("Done: {0} files ({1} from list), {2:N1} MB -> {3}" -f $count, $fromList, ($bytes / 1MB), $Out)
