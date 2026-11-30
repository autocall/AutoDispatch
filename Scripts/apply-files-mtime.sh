#!/usr/bin/env bash
# Восстановить даты изменения документов на хосте по списку с V1 (Scripts/export-files-mtime.ps1): FileZilla залила E:\Files без
# «Preserve timestamps», дата изменения стала датой заливки, а App показывает именно её (audit C4). Содержимое не трогается, меняется
# только время изменения. AI/wiki/data-migration.md «Файлы». Запускать на хосте под root, до Scripts/copy-dispatch-files.sh
# (rsync -a перенесёт исправленные даты в /home/autodispatch/files).
#
# Файл с другим размером, чем в V1 (изменён в V1 после заливки), не трогается — придёт досинком; список — в files-mtime-size-differs.txt
# рядом со списком. Файлы, которых нет на хосте, только считаются.
#
# С машины разработки (скрипт в рабочей копии с CRLF — sed убирает \r):
#   sed 's/\r$//' Scripts/apply-files-mtime.sh | ssh root@67.220.74.190 'cat > /root/apply-files-mtime.sh'
#   ssh root@67.220.74.190 'bash /root/apply-files-mtime.sh /home/safer/temp/files-mtime.txt'
# Параметры: LIST [--src DIR] (по умолчанию /home/safer/temp; если там есть подкаталог Files — берётся он);
# --lower — первый каталог пути в нижнем регистре, для уже скопированного /home/autodispatch/files.
set -euo pipefail
export LC_ALL=C

list=""
src=/home/safer/temp
lower=0
while [ $# -gt 0 ]; do
    case "$1" in
        --src) src=$2; shift ;;
        --lower) lower=1 ;;
        -*) echo "usage: $0 LIST [--src DIR] [--lower]"; exit 1 ;;
        *) list=$1 ;;
    esac
    shift
done
[ -f "$list" ] || { echo "usage: $0 LIST [--src DIR] [--lower]"; exit 1; }
[ -d "$src/Files" ] && src="$src/Files"
[ -d "$src" ] || { echo "source not found: $src"; exit 1; }
differs="$(dirname "$list")/files-mtime-size-differs.txt"
echo "list: $list, files: $src"

sed 's/\r$//' "$list" | perl -e '
    my ($src, $lower, $differs) = @ARGV;
    open(my $log, ">", $differs) or die "$differs: $!";
    my ($set, $same, $size, $missing, $n) = (0, 0, 0, 0, 0);
    while (my $line = <STDIN>) {
        chomp $line;
        my ($time, $length, $path) = split /\t/, $line, 3;
        next unless defined $path;
        $path =~ s{^([^/]+)}{lc $1}e if $lower;
        my $file = "$src/$path";
        my @st = stat $file;
        if (!@st) { $missing++; }
        elsif ($st[7] != $length) { $size++; print $log "$path\n"; }
        elsif ($st[9] == $time) { $same++; }
        else { utime($st[8], $time, $file) or die "$file: $!"; $set++; }
        print STDERR "$n lines\n" if ++$n % 100000 == 0;
    }
    close $log;
    print "fixed: $set, already right: $same, size differs (skipped): $size, not on host: $missing\n";
' "$src" "$lower" "$differs"
echo "size differs: $differs"
