# HTTPS de integración en el notebook

La imagen del frontend debe incluir la nueva plantilla de Nginx. La imagen anterior ignora el fragmento HTTPS. Verificar la revisión antes de activar pagos.

1. Guardar los Compose, overrides, archivos de entorno y digest de las imágenes actuales en una ubicación privada. Mantener Watchtower aislado durante la preparación.
2. En la VM frontend, instalar en /etc/dumbo/tls/frontend.crt la cadena de certificados y en /etc/dumbo/tls/frontend.key la clave privada con acceso restringido. El certificado debe incluir la IP 192.168.56.11 en el SAN y ser de confianza para el navegador del notebook. Conservar la clave de la CA fuera de las VM. Si se usa un dominio, sustituir el origen en toda la configuración.
3. Copiar https.conf y compose.https.yaml junto al Compose actual. En el .env del frontend, si el override existente se llama compose.override.yaml, definir COMPOSE_FILE=compose.yaml:compose.override.yaml:compose.https.yaml en Ubuntu. Si ya existe COMPOSE_FILE, conservar la lista y añadir el archivo HTTPS al final una sola vez. Confirmar API_UPSTREAM=http://192.168.56.12:8080 y FRONTEND_BIND_ADDRESS=192.168.56.11.
4. En la VM backend integrar los cambios de compose.yaml conservando las opciones locales. Verificar product-images en /data/product-images. Definir APP_PUBLIC_BASE_URL=https://192.168.56.11 y WEBPAY_RETURN_URL=https://192.168.56.11/api/webpay/return. Mantener WEBPAY_ENABLE_START=false durante la preparación. Proteger las credenciales de integración.
5. Ejecutar la comprobación previa de abajo antes de reemplazar ningún contenedor. Solo si pasa y hay autorización de despliegue, ejecutar `sudo docker compose up -d --no-deps api` en backend y `sudo docker compose up -d --no-deps frontend` en frontend. Revisar `sudo docker compose exec -T frontend nginx -t` y verificar el acceso desde el notebook.
6. Abrir la tienda directamente por HTTPS desde el inicio de sesión. Probar importación válida mayor de 1 MiB y menor de 5 MiB, rechazo de archivo mayor de 5 MiB, imagen válida de entre 1 y 2 MiB y enlace de recuperación. Verificar que los límites de negocio los aplique la API.
7. Con el retorno HTTPS y las credenciales de integración verificados, habilitar Webpay y recrear solo la API con Compose. Ensayar aprobación y anulación. Volver a habilitar Watchtower tras comprobar las revisiones que publicará latest.

Para revertir, aislar Watchtower, restaurar los archivos previos y fijar las imágenes por digest en el último override efectivo. Recrear únicamente los servicios de aplicación. Conservar los volúmenes y la base de datos.

## Comprobación previa obligatoria

En backend ejecutar `sudo docker compose config --quiet`. Si falta APP_PUBLIC_BASE_URL, configurar el origen público antes de continuar. En frontend, el destino de la redirección en https.conf debe coincidir con ese origen. Si cambia la IP, actualizar también el certificado y el retorno de Webpay.

En la VM frontend, desde el directorio Compose, ejecutar este bloque completo. Prueba la imagen candidata sin publicar puertos ni reemplazar el servicio activo. Ante cualquier error, detener el despliegue.

```bash
(
  set -eu
  sudo docker compose config --quiet
  for file in ./https.conf /etc/dumbo/tls/frontend.crt /etc/dumbo/tls/frontend.key; do
    sudo test -f "$file" && sudo test -s "$file" && sudo test -r "$file" || {
      echo "Archivo ausente, vacío o ilegible: $file" >&2
      exit 1
    }
  done
  sudo openssl x509 -in /etc/dumbo/tls/frontend.crt -checkend 0 -noout
  config=$(sudo docker compose run --rm --no-deps -T frontend nginx -T)
  echo "$config" | grep -F 'listen 443 ssl;'
  echo "$config" | grep -F 'return 308 https://192.168.56.11$request_uri;'
)
```

## Verificación desde Windows

Con el override activo, HTTP solo redirige al origen fijo. El modo base conserva HTTP para desarrollo. Usar HTTPS directamente para credenciales y pagos, ya que la primera solicitud HTTP viaja sin cifrar.

```powershell
curl.exe -I "http://192.168.56.11/catalogo?q=pan"
curl.exe -i "https://192.168.56.11/api/health/ready"
```

Esperar 308 con Location igual a `https://192.168.56.11/catalogo?q=pan` y luego 200 con certificado válido.
