# Dumbo · Pruebas de navegador

Desde la raíz del repositorio, con PowerShell 7.3 o superior, Node 24, .NET 10, Chrome y PostgreSQL local. Los ejecutables `initdb`, `pg_ctl` y `createdb` deben estar en el PATH. Se necesita el [seeder del Hito 3](../deploy/SeederH3/README.md).

```powershell
npm.cmd ci --prefix frontend
npm.cmd ci --prefix e2e
pwsh -NoProfile -File e2e/run.ps1
```

Si las dependencias están instaladas basta el último comando. Para repetir un escenario usa `pwsh -NoProfile -File e2e/run.ps1 --grep Cliente`.

## Qué se ejecuta

1. Compila la API y la semilla. Crea un clúster temporal con contraseña aleatoria en 127.0.0.1, puerto 58180.
2. Carga la base de prueba. Arranca ASP.NET en 15880 y Angular en 14280 con un proxy exclusivo. Mantén estos tres puertos libres.
3. Abre Chrome sin interfaz, con sesiones separadas. Usa un único proceso de pruebas para limitar el consumo de memoria.
4. Cierra los servicios y elimina el directorio temporal de esa ejecución, incluidos los correos locales. Los diagnósticos de Playwright quedan en `e2e/test-results`. Pueden incluir enlaces temporales, no los publiques.

| Flujo | Comprobación |
|---|---|
| Registro | Revisión de datos, confirmación y mensaje de alta |
| Recuperación | Solicitud, lectura de correo en disco y cambio de contraseña |
| Catálogo | Búsqueda, carga de foto, vista rápida y ficha |
| Carrito | Lectura inicial, agregar, aumentar, subtotal, omitir sugerencias, revisar, cancelar el diálogo y quitar |
| Gestión | Alta manual por trabajador y restricción de acceso a gestión de trabajadores |
| Administración | Consulta de trabajadores con cuenta administradora |
| Importación | Rechazo de precio negativo y confirmación de CSV válido |

## Pagos

La API arranca sin credenciales de Webpay ni Resend. Primero se verifica que el botón de pago esté deshabilitado. Luego Playwright modifica únicamente `paymentEnabled` en la respuesta de revisión para abrir y cancelar el diálogo. No hay redirección bancaria.

Para ejecutar también las pruebas de backend de Webpay con una segunda base desechable y sin pagos reales, usa:

```powershell
$env:DUMBO_CHECK_WEBPAY = '1'
try { pwsh -NoProfile -File e2e/run.ps1 }
finally { Remove-Item Env:DUMBO_CHECK_WEBPAY }
```

Queda fuera de este ensayo la validación de la pasarela externa, HTTPS de las VM, replicación y reportes del worker.
