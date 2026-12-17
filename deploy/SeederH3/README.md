# Dumbo · Datos de prueba del Hito 3

Herramienta independiente para ensayar gestión y comparar RF-008 con la base transaccional. Ejecutar desde la raíz con .NET 10 y PostgreSQL local. No conectar a las VM ni usar un túnel. Mantener deshabilitados los servicios externos de la aplicación.

## Preparar la demo en PowerShell 7

Usa una instancia local de prueba en el puerto indicado y un usuario autorizado para crear la base. Si el nombre ya existe, revisa la instancia antes de continuar.

```powershell
$env:PGHOST = '127.0.0.1'
$env:PGPORT = '5432'
$env:PGUSER = 'postgres'
createdb dumbo_demo_h3
if ($LASTEXITCODE) { throw 'No se creó la base de demo' }
$env:DUMBO_DEMO_DB = "Host=127.0.0.1;Port=$env:PGPORT;Username=$env:PGUSER;Database=dumbo_demo_h3"
try {
    $env:PGPASSWORD = Read-Host 'Clave de PostgreSQL' -MaskInput
    $env:DUMBO_DEMO_PASSWORD = Read-Host 'Clave exclusiva de demo de al menos 12 caracteres' -MaskInput
    dotnet run --project deploy/SeederH3
    if ($LASTEXITCODE) { throw 'Revisa el resultado del seeder' }
    psql -d dumbo_demo_h3 -v ON_ERROR_STOP=1 -f deploy/SeederH3/verificar.sql
} finally {
    Remove-Item Env:PGPASSWORD, Env:DUMBO_DEMO_PASSWORD -ErrorAction SilentlyContinue
}
```

La herramienta aplica las migraciones de EF a la base vacía y después carga los datos en una transacción. Una base con usuarios, pedidos o productos se rechaza con código 2. No hay limpieza automática. Para repetir con una fecha fija usa otra instancia vacía y agrega `-- 2026-12-15` a la orden de dotnet. Por defecto toma hoy en Santiago.

Para probar la interfaz, inicia la API local con `ConnectionStrings__Dumbo` apuntando a esta base y un usuario de aplicación con los permisos correspondientes. El seeder no crea roles de PostgreSQL ni modifica la conexión de la API.

| Rol | Correo |
|---|---|
| Clientes | ana@example.invalid y bruno@example.invalid |
| Trabajador | carla@example.invalid |
| Administrador | dario@example.invalid |

Las cuatro cuentas están activas y usan la clave de demo ingresada. Se generan hashes individuales de Identity. Los pedidos son históricos sintéticos sin tokens de pago ni correos en cola. El stock del catálogo representa el saldo final.

## Valores de control antes de operar

El corte D incluye ventas anteriores a las 00:00 de D en Chile. En las consultas, las filas sin día o sin categoría corresponden a totales.

| Día | Pedidos pagados | Venta CLP |
|---|---:|---:|
| D − 7 | 1 | 9.140 |
| D − 3 | 1 | 10.420 |
| D − 2 | 1 | 6.160 |
| D − 1 | 2 | 12.330 |
| **Total** | **5** | **38.050** |

- 25 unidades, 5 por pedido y ticket promedio de $7.610. El ticket mide ventas brutas. La utilidad requiere costos.
- Excluir de ventas un pedido Cancelled de $4.180 y uno NotCompleted de $4.470.
- Por unidades lideran arroz (7), leche (6) y agua (5). Las cinco primeras categorías son Despensa, Lácteos, Bebidas, Panadería y Frutas y verduras.
- 40 productos, 10 referencias a fotos de prueba del frontend, 585 unidades en stock, 5 agotados y 4 con saldo positivo inferior al mínimo de 5.
- La consulta lee el origen. Para comparar con el worker, esperar un corte que cubra los pedidos y seleccionar el mismo período. El seeder no escribe en reportes.
