#!/usr/bin/env bash
# Compara una copia del volumen con una exportación de products.image_url.
set -euo pipefail
export LC_ALL=C
umask 077
if [[ $# != 3 || ! -d $1 || ! -f $2 ]]; then
  echo "Uso: bash auditar-imagenes.sh carpeta referencias.txt directorio-nuevo" >&2
  exit 2
fi
mkdir -- "$3"
awk '{sub(/\r$/, ""); if ($0 !~ /^\/api\/media\/products\/[a-z0-9-]+\.(png|jpg)$/) exit 1;
      sub(/^\/api\/media\/products\//, ""); print}' "$2" | sort -u > "$3/referencias.txt"
find "$1" -maxdepth 1 -type f \( -name '*.jpg' -o -name '*.png' \) -printf '%f\n' | sort -u > "$3/archivos.txt"
comm -23 "$3/referencias.txt" "$3/archivos.txt" > "$3/faltantes.txt"
comm -13 "$3/referencias.txt" "$3/archivos.txt" > "$3/sin-referencia.txt"
(cd "$1" && find . -maxdepth 1 -type f -print0 | sort -z | xargs -0 -r sha256sum) > "$3/SHA256SUMS"
wc -l "$3"/*.txt
