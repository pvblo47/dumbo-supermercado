# Dumbo Supermercados · Carga controlada para el Hito 3

**Primero ejecuta el ensayo.** La carga pertenece a la base transaccional de demostración del notebook. No uses el SeederH3 de bases vacías aquí. El script no ejecuta migraciones ni crea tablas de reportes.

## 1. Alcance y datos

| Concepto | Antes según auditoría | Después esperado |
|---|---:|---:|
| Productos | 4 | 40 |
| Productos con foto | 0 | 10 |
| Clientes | 2 | 4 |
| Trabajador y administrador | 0 | 1 de cada rol |
| Pedidos | 0 | 7 |
| Ventas pagadas | 0 | 5 por $38.050 CLP |
| Reservas abiertas de demo | 0 | 0 |

Se conservan los ID y atributos de los productos existentes. Solo se completan imágenes vacías para referencias coincidentes. El stock representa el saldo actual. Los productos nuevos tienen mínimo 5. Los cuatro iniciales conservan su mínimo. Las fotos están en el frontend bajo `/demo/products/`. No se copian archivos al volumen de imágenes ni se reemplazan referencias reales.

Los pedidos de prueba pertenecen a dos clientes ficticios. Las líneas guardan precios históricos del catálogo de prueba, independientes de los precios actuales. No se descuentan nuevamente existencias, no hay cobros, tokens Webpay ni envíos de correo. Estas ventas sí se verán en los informes reales del entorno de demostración. No usar en producción.

| Cuenta | Acceso |
|---|---|
| dario.h3@example.invalid | Administrador. Escribe su clave durante la carga |
| carla.h3@example.invalid | Trabajadora. Escribe su clave durante la carga |
| ana.h3@example.invalid y bruno.h3@example.invalid | Historial sintético. Contraseñas aleatorias descartadas |

Usa tu cliente real para la prueba de Resend y compra. Guarda las claves de gestión en privado. La repetición no las cambia.

## 2. Transferencia desde el notebook

Si ya tienes el ZIP verificado, conserva su huella original. Para generar un paquete nuevo desde la raíz del repositorio, usa PowerShell 7 en Windows. El catálogo proviene de `deploy/catalogo-demo.sql`. El paquete excluye las pruebas que crean un clúster local.

```powershell
$ErrorActionPreference = 'Stop'
$dir = [IO.Directory]::CreateTempSubdirectory('carga-h3-').FullName
foreach ($file in 'GUIA.md','PRUEBAS.md','cargar.py','carga.sql','verificar.sql') {
    Copy-Item -LiteralPath "deploy/carga-h3/$file" -Destination $dir
}
Copy-Item -LiteralPath deploy/catalogo-demo.sql -Destination $dir
$sums = Get-ChildItem -LiteralPath $dir -File | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
}
[IO.File]::WriteAllText("$dir/SHA256SUMS", ($sums -join "`n") + "`n")
Compress-Archive -Path "$dir/*" -DestinationPath ./Dumbo-Carga-H3.zip
Get-FileHash ./Dumbo-Carga-H3.zip -Algorithm SHA256
```

Usa un destino sin un ZIP anterior y guarda la nueva huella por separado. La suma del paquete histórico documentada en [PRUEBAS.md](PRUEBAS.md) solo corresponde a la versión del ensayo del 16 de diciembre.

Copia el ZIP a Descargas. En PowerShell, compara el SHA-256 del ZIP con el entregado. Usa un directorio nuevo para evitar mezclar versiones.

```powershell
Set-Location "$HOME/Downloads"
Get-FileHash .\Dumbo-Carga-H3.zip -Algorithm SHA256
Expand-Archive .\Dumbo-Carga-H3.zip -DestinationPath .\Dumbo-Carga-H3
scp -r .\Dumbo-Carga-H3 pvblodev@192.168.56.13:~/
ssh -t pvblodev@192.168.56.13
```

## 3. Previo en Ubuntu principal

Usa una ventana sin compras, ediciones ni cortes del worker. Mantén la réplica operativa. No cambies Watchtower, NAT ni los volúmenes. Si la VM usa sudo para Docker, introduce la contraseña en la terminal privada. Revisa los scripts y sus sumas antes de ejecutarlos.

```bash
cd ~/Dumbo-Carga-H3
sha256sum -c SHA256SUMS
hostname
ip -4 -brief address
free -h
df -h / /var/lib/docker
sudo docker ps --format '{{.Names}} {{.Status}}'
sudo docker exec -i dumbo-db-dev-db-1 psql -X -U dumbo_admin -d dumbo < verificar.sql
```

Verifica host `dumbo-bd`, IP 192.168.56.13, réplica=false, 11 migraciones, 2 clientes y 4 productos en la primera ejecución. Confirma streaming y espacio libre para respaldo, copia restaurada y WAL. Si difiere, investiga antes de aplicar. El script exige Python 3.8+, Docker local y acceso del propietario a crear y retirar la base temporal. Si falla autenticación, no debilites pg_hba.conf ni imprimas claves.

## 4. Ensayo obligatorio

**Zona horaria.** La huella incluye fechas serializadas como JSON. En el notebook se usó `America/Santiago` para las sesiones de comparación, tanto en la copia como en el origen. Verifica con `SHOW TimeZone` que las conexiones utilizadas para las huellas coincidan con la zona que fija la transacción. Si difieren, detente y ajusta el entorno de sesión del auxiliar de mantenimiento. No desactives la verificación ni cambies la zona global del servidor.

```bash
sudo -H python3 cargar.py
```

Se crea un respaldo personalizado en `/root/dumbo-backups/pre-carga-h3-*/` con SHA-256. Se restaura en una base temporal del mismo clúster, se comparan las tablas afectadas y se ejecuta dos veces la carga en esa copia. Solo se retira la copia temporal creada por el proceso. Esto genera WAL, también en la réplica.

Espera 36 productos añadidos, 4 fotos completadas, 4 cuentas nuevas, 7 pedidos, luego «Carga ya presente» y dos resultados `7|38050`. Si el catálogo o los datos difieren, detente. Repite la consulta de la sección 3. La base principal debe seguir igual.

Antes de continuar copia el respaldo **fuera** de la VM. Sustituye RUTA por el directorio exacto impreso. En Ubuntu:

```bash
RUTA=/root/dumbo-backups/pre-carga-h3-REEMPLAZAR
DEST=$(mktemp -d "$HOME/backup-h3-XXXXXXXX")
sudo install -m 600 -o "$(id -un)" "$RUTA/dumbo.dump" "$RUTA/SHA256SUMS" "$DEST/"
echo "$DEST"
(cd "$DEST" && sha256sum -c SHA256SUMS)
```

En otra terminal del notebook, sustituye el sufijo por el mostrado. Usa una carpeta privada fuera del repositorio.

```powershell
scp -r pvblodev@192.168.56.13:/home/pvblodev/backup-h3-XXXXXXXX "$env:LOCALAPPDATA/"
Set-Location "$env:LOCALAPPDATA/backup-h3-XXXXXXXX"
if ((Get-FileHash .\dumbo.dump).Hash -ne ((Get-Content .\SHA256SUMS) -split ' ')[0]) { throw 'Respaldo diferente' }
```

## 5. Aplicación con autorización

En Ubuntu, desde la carpeta del paquete:

```bash
sudo -H python3 cargar.py --aplicar
```

Se genera otro respaldo y se repite el ensayo. Anota esta última ruta y copia también ese respaldo al notebook con los pasos anteriores, idealmente antes de confirmar. Escribe primero la contraseña de Carla y después la de Dario, ambas distintas y de al menos 14 caracteres. Confirma con `APLICAR DUMBO` solo si el ensayo fue correcto. Cualquier otra respuesta cancela.

El script bloquea escrituras en las cuatro tablas durante la transacción y comprueba que sigan iguales al respaldo. Si falla, se revierten las filas. Una secuencia de identificadores puede avanzar incluso con rollback. No restablezcas secuencias. Si se pierde la conexión al confirmar, consulta el estado antes de repetir.

## 6. Verificación y presentación

Ejecuta de nuevo `verificar.sql` en la principal. En 192.168.56.14 usa el nombre real del contenedor y una cuenta autorizada de lectura para consultar el mismo archivo. Nunca ejecutes la carga en la réplica. Comprueba réplica=true, los mismos totales y WAL en streaming. Espera a que la réplica alcance a la principal.

Con la aplicación actualizada abre el catálogo y verifica fotos, agotados, login y permisos. En RF-008 espera un corte o ejecuta el corte manual acordado cuando el worker esté disponible. Elige desde D−7 hasta D−1 inclusive, donde D es el día de la primera carga en Chile. Se esperan 25 unidades, ticket promedio $7.610, 5 ventas y 2 pedidos excluidos (Cancelled y NotCompleted). Las compras adicionales cambian los totales globales.

## 7. Recuperación

Si falló el ensayo, no apliques. Si ya se confirmó una carga incorrecta, pausa escrituras y resguarda también el estado actual. Identifica el respaldo inmediatamente anterior a la **primera** carga. Una repetición posterior ya puede contener la demo. Verifica su SHA-256 antes de restaurar. Desde Ubuntu, con RUTA apuntando al respaldo elegido:

```bash
(cd "$RUTA" && sha256sum -c SHA256SUMS)
```

Si RUTA está en /root usa una consola de administrador o la copia privada verificada. Solo después de verificar, restaura a una base **nueva** para inspección:

```bash
REC="dumbo_revision_$(date +%Y%m%d%H%M%S)"
sudo docker exec dumbo-db-dev-db-1 createdb -U dumbo_admin -T template0 "$REC" &&
  sudo cat "$RUTA/dumbo.dump" | sudo docker exec -i dumbo-db-dev-db-1 pg_restore -U dumbo_admin --exit-on-error -d "$REC" &&
  sudo docker exec -i dumbo-db-dev-db-1 psql -X -U dumbo_admin -d "$REC" < verificar.sql
```

Compara usuarios, productos, pedidos, permisos y migraciones. La restauración aislada no redirige la API. Si hay escrituras posteriores, concílialas antes de cualquier cambio de base. Decide el cambio de conexión con Pablo y valida API, worker y réplica. No borres ni sobrescribas la base original. No promuevas la réplica para recuperar datos, pues también recibe la carga.
