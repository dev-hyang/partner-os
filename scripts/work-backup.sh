#!/usr/bin/env bash
# Back up the work database (ADR-0011). Run where Docker runs (inside WSL), from anywhere:
#   bash scripts/work-backup.sh backup                    dump the database, check the dump, keep the newest 7
#   bash scripts/work-backup.sh list                      show the backups
#   bash scripts/work-backup.sh restore <file> <new-db>   restore into a NEW database; never over an existing one
#
# Backups stay in a local Docker volume, because work data may live only in local Docker on this laptop. Do not copy
# them to a synced folder, a cloud drive or this repository. The volume shares a disk with the database, so this
# protects against mistakes and bad migrations, not against losing the laptop.
# No password is needed or read: the commands run inside the database container.
set -euo pipefail
umask 077

service="${WORK_BACKUP_SERVICE:-db-work}"
database="${WORK_BACKUP_DATABASE:-partneros_work}"
volume="${WORK_BACKUP_VOLUME:-partner-os_work-backups}"
keep=7

fail() { echo "work-backup: $*" >&2; exit 1; }

container() {
  local ids
  ids="$(docker ps -q --filter "label=com.docker.compose.service=${service}")"
  [ -n "$ids" ] || fail "no running container for ${service}. Start it: docker compose --profile work up -d"
  [ "$(wc -l <<<"$ids")" -eq 1 ] || fail "more than one container runs ${service}; stop the extra one first."
  echo "$ids"
}

# A short-lived container from the database's own image, with only the backup volume and no network.
in_volume() { docker run --rm -i --network none -v "${volume}:/backups" --entrypoint sh "$image" -c "$1" sh "${@:2}"; }

check_name() { [[ "$1" =~ ^${database}-[0-9]{8}T[0-9]{6}Z\.dump$ ]] || fail "'$1' is not a backup name; see: list"; }

backup() {
  local file
  file="${database}-$(date -u +%Y%m%dT%H%M%SZ).dump"
  # Written as .partial and renamed after the check, so an interrupted dump never looks like a backup.
  docker exec "$db" pg_dump -U partneros -d "$database" -Fc | in_volume 'umask 077; cat > "/backups/$1.partial"' "$file" \
    || { in_volume 'rm -f "/backups/$1.partial"' "$file"; fail "the dump failed; nothing was saved."; }
  in_volume 'pg_restore --list "/backups/$1.partial" > /dev/null && mv "/backups/$1.partial" "/backups/$1"' "$file" \
    || fail "the dump cannot be read back; ${file}.partial is not a backup."
  in_volume 'cd /backups && ls -1 "$1"-*.dump | sort -r | tail -n "+$2" | xargs -r rm -f --' "$database" "$((keep + 1))"
  echo "Saved ${file} in volume ${volume}."
}

restore() {
  local file="$1" target="$2"
  check_name "$file"
  [[ "$target" =~ ^[a-z][a-z0-9_]{0,62}$ ]] || fail "'${target}' is not a database name (a-z, 0-9, _)."
  in_volume 'test -f "/backups/$1"' "$file" || fail "there is no backup ${file}."
  # createdb refuses a name that exists, so a restore can never overwrite data.
  docker exec "$db" createdb -U partneros "$target" || fail "could not create ${target}; nothing was restored."
  in_volume 'cat "/backups/$1"' "$file" | docker exec -i "$db" pg_restore -U partneros -d "$target" --exit-on-error \
    || fail "the restore into ${target} stopped with an error; ${database} is unchanged."
  echo "Restored ${file} into ${target}; ${database} is unchanged. To use it, set Database__Database=${target}."
}

case "${1:-}/$#" in
  backup/1|list/1|restore/3) ;;
  *) fail "usage: work-backup.sh backup | list | restore <file> <new-db>" ;;
esac
db="$(container)"
image="$(docker inspect --format '{{.Image}}' "$db")"
case "$1" in
  backup) backup ;;
  list) in_volume 'ls -lh /backups' ;;
  restore) restore "$2" "$3" ;;
esac
