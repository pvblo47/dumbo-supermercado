# Imágenes de productos · Respaldo y recuperación

La API escribe en /data/product-images, montado en el volumen product-images. Mantener el mismo proyecto Compose y volumen al actualizar la imagen. Registrar el nombre real del volumen antes de recrear la API. Evitar down -v. La réplica WAL y pg_dump cubren la referencia products.image_url, no los archivos.

El alta y la importación requieren subir primero las imágenes. Usar el nombre normalizado devuelto por la API. Máximo 10 JPG o PNG de 2 MiB cada uno. Se comprueba la decodificación del primer cuadro con SkiaSharp y se limita a 16 777 216 píxeles por memoria. Si falta una foto, el catálogo muestra «Sin imagen».

## Copia coordinada

Durante una pausa de altas, cargas y ediciones, tomar también el respaldo habitual de PostgreSQL. En el directorio Compose de la VM principal, exportar las referencias del almacenamiento local y transferir el archivo por SSH al directorio de trabajo de la VM de API.

```bash
umask 077
docker compose exec -T db psql -XAt -v ON_ERROR_STOP=1 -U dumbo_admin -d dumbo \
  -c "SELECT DISTINCT image_url FROM public.products WHERE image_url LIKE '/api/media/products/%'" > referencias.txt
```

En la VM backend, junto al Compose y al script de deploy/vm-backend, ejecutar en Bash. Verificar que el montaje existe antes de copiar.

```bash
set -eu
umask 077
docker inspect "$(docker compose ps -q api)" --format '{{json .Mounts}}'
destino=$(mktemp -d "$HOME/dumbo-media-XXXXXXXX")
mkdir "$destino/files"
docker compose cp api:/data/product-images/. "$destino/files/"
bash auditar-imagenes.sh "$destino/files" referencias.txt "$destino/auditoria"
(cd "$destino/files" && sha256sum -c ../auditoria/SHA256SUMS)
echo "$destino"
```

Si el volumen está vacío el manifiesto también estará vacío. En ese caso comprobar que referencias.txt está vacío antes de aceptar la copia. Revisar faltantes.txt y sin-referencia.txt. Una carga pendiente puede quedar sin referencia y varios productos pueden compartir archivo. Conservarlos hasta revisar. Copiar el directorio completo fuera de la VM junto al respaldo SQL de la misma ventana.

## Recuperar un archivo faltante

Verificar de nuevo el manifiesto desde files. Con las cargas detenidas, elegir un nombre de faltantes.txt del inventario actual que exista en la copia verificada. Ejemplo para pan.jpg con la API encendida, desde el directorio Compose y con destino apuntando al respaldo.

```bash
docker compose exec -T api sh -ec '
  cd /data/product-images
  tmp=$(mktemp .restore-XXXXXXXX)
  trap "rm -f -- $tmp" EXIT
  cat > "$tmp"
  test -s "$tmp"
  ln "$tmp" pan.jpg
' < "$destino/files/pan.jpg"
docker compose exec -T api sha256sum /data/product-images/pan.jpg
sha256sum "$destino/files/pan.jpg"
```

El enlace falla si el nombre ya existe. Comparar ambos hashes y abrir /api/media/products/pan.jpg desde la tienda. Repetir el inventario y verificar el catálogo después de actualizar el contenedor. Probar primero en un volumen separado. El ensayo local de reinicio de la API usa una carpeta temporal y no certifica el montaje real de la VM.
