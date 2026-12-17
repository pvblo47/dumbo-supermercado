# Pruebas locales · 16 de diciembre de 2026

Entorno de prueba en Windows, PostgreSQL 18.4, Python 3.14 y API .NET 10 en Release. Se usaron datos ficticios con las 11 migraciones, dos clientes y cuatro SKU iniciales. La ejecución terminó con código 0.

| Escenario | Resultado |
|---|---|
| Respaldo y restauración en copia | Datos coincidentes antes de la carga |
| Ensayo doble y cancelación | Origen sin cambios |
| Base distinta, migraciones distintas y huella desactualizada | Rechazo sin cambios |
| Correo y SKU ocupados por otra identidad | Rechazo sin cambios |
| Error forzado tras todas las inserciones | Filas originales intactas |
| Foto, precio, mínimo y cantidad personalizados | Conservados |
| Carga | 40 productos, 6 cuentas, 7 pedidos, 10 referencias con archivo local |
| Ventas de control | 5 pagadas, $38.050 y 25 unidades |
| Repetición con claves diferentes | Mismas filas y contraseñas anteriores |
| Pedido histórico alterado | Rechazo |
| API | Login de 4 cuentas con rol correcto, carritos de ambos clientes sin bloqueo |
| Efectos externos | 0 correos en cola, 0 reservas abiertas. Sin llamadas de pago |
| Recuperación en otra base | 2 usuarios, 4 productos, 0 pedidos |

El ensayo local usa `deploy/SeederH3` de la [PR #38](https://github.com/pvblo47/dumbo-supermercado/pull/38) para construir los datos iniciales. Ejecutarlo en una revisión que incluya ambos cambios. La carga en la VM funciona sin ese proyecto. Desde la raíz, con las herramientas de PostgreSQL en PATH:

```powershell
dotnet build backend/src/Dumbo.Api -c Release
dotnet build deploy/SeederH3 -c Release
python -B -u deploy/carga-h3/test_local.py
```

El ensayo automatizado crea un clúster local temporal. Los errores SQL de los casos negativos son esperados. No se incluye el programa de pruebas en el ZIP de la VM. No se ensayó Docker, PostgreSQL 17, SSH, la réplica física ni el worker de reportes en este PC. El ensayo del notebook usa el contenedor real, PostgreSQL 17 y una copia temporal del respaldo.


## Validación en las VM · PostgreSQL 17.12

Resumen del ensayo y de la ejecución del notebook del 16 de diciembre de 2026. Los informes originales, los respaldos y los registros de operación permanecen en el notebook. La huella del ZIP utilizado fue `e932d5196a36b6839e1908e4184bf3105ef0d5dc202212b8328da94550cf11cf`.

1. Se restauró el respaldo en una base temporal y se ensayó dos veces. Las huellas coincidieron después de la segunda carga. La principal conservó los dos clientes y cuatro productos.
2. Durante el mantenimiento se detuvo la API. El auxiliar corrigió la comprobación del estado de la API y alineó las sesiones de comparación en `America/Santiago`. El paquete de carga permaneció intacto.
3. Tras respaldar y verificar la copia en Windows, se confirmó la transacción a las 19:47:12. La ejecución se realizó únicamente en la principal. Se preservaron los dos clientes y los ID, precios y existencias de los cuatro productos originales.

| Comprobación SQL | Principal | Réplica |
|---|---:|---:|
| Productos / referencias a fotos | 40 / 10 | 40 / 10 |
| Clientes / trabajadores / administradores | 4 / 1 / 1 | 4 / 1 / 1 |
| Pagados / cancelados / no completados | 5 / 1 / 1 | 5 / 1 / 1 |
| Ventas pagadas / unidades | $38.050 / 25 | $38.050 / 25 |
| Ticket promedio | $7.610 | $7.610 |
| Reservas abiertas / correos pendientes | 0 / 0 | 0 / 0 |
| Migraciones | 11 | 11 |

La replicación física asíncrona se observó en `streaming`. La posición WAL pasó de `0/4DE3498` a `0/4E0EDF8`. La primera observación de la réplica al día fue a los 258 ms, incluidas las consultas SSH. Es un intervalo de observación, sin garantía de latencia. La diferencia al verificar fue de 0 bytes y coincidieron las huellas de las nueve tablas públicas.

Se restableció la API anterior (`195253a`) y el catálogo respondió con 40 productos. Quedaron pendientes la validación visual de las fotos y el acceso a Gestión con la aplicación actualizada. Los importes son valores de control del origen transaccional para RF-008.
