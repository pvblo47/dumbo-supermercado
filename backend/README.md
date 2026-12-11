# Backend · Dumbo Supermercados

API HTTP en ASP.NET Core 10. Los controladores reciben las solicitudes, los casos de uso aplican las reglas y Entity Framework Core guarda los datos en PostgreSQL 17.

[Inicio del proyecto](../README.md) · [Frontend](../frontend/README.md) · [Contratos de API](../docs/CONTRATOS_API.md)

Si usas VS Code, puedes agregar soporte para C# y depuración de .NET. [C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit)

## Preparar PostgreSQL

Necesitas el **SDK de .NET 10**, Docker y el `.env` local descrito en el [arranque rápido](../README.md#arranque-rápido). Ejecuta los comandos del README de backend desde la raíz del repositorio.

```sh
docker compose up -d --wait db
dotnet restore backend/Dumbo.sln --locked-mode --configfile NuGet.config
dotnet tool restore
```

Guarda la conexión con `dotnet user-secrets`. Sustituye `TU_CLAVE_LOCAL` por la contraseña de PostgreSQL de tu `.env`. Ajusta el puerto, la base y el usuario si cambiaste sus valores.

```sh
dotnet user-secrets set "ConnectionStrings:Dumbo" "Host=localhost;Port=5432;Database=dumbo;Username=dumbo;Password=TU_CLAVE_LOCAL;Timeout=3;Command Timeout=5" --project backend/src/Dumbo.Api
```

Aplica las migraciones a tu base local. En PowerShell:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project backend/src/Dumbo.Infrastructure --startup-project backend/src/Dumbo.Api
```

En Bash, selecciona el entorno con `export ASPNETCORE_ENVIRONMENT=Development` y ejecuta el mismo comando de EF. La API requiere aplicar las migraciones de forma explícita.

Después de migrar, carga **40 productos de demostración en siete categorías**. Hay productos disponibles, con pocas unidades y agotados para probar los filtros y el carrito. Puedes repetir la carga para completar referencias de imagen faltantes.

```sh
docker compose cp deploy/catalogo-demo.sql db:/tmp/catalogo-demo.sql
docker compose exec -T db psql -U dumbo -d dumbo -v ON_ERROR_STOP=1 -f /tmp/catalogo-demo.sql
```

## Ejecutar la API

Si levantaste la aplicación completa en Docker, detén primero los contenedores `frontend` y `api` con `docker compose stop frontend api`. PostgreSQL puede seguir funcionando.

```sh
dotnet run --project backend/src/Dumbo.Api --launch-profile http
```

| Dirección local | Qué comprueba |
| --- | --- |
| [`/api/health`](http://localhost:5080/api/health) | La API está en ejecución. |
| [`/api/health/ready`](http://localhost:5080/api/health/ready) | La API puede conectarse a PostgreSQL. |
| [`/api/products`](http://localhost:5080/api/products) | El catálogo puede consultar la tabla de productos. |
| [`/openapi/v1.json`](http://localhost:5080/openapi/v1.json) | Contrato OpenAPI disponible en `Development`. |

## Dónde hacer cada cambio

| Proyecto | Responsabilidad |
| --- | --- |
| [`Dumbo.Api`](src/Dumbo.Api) | Controladores, autenticación, contratos HTTP y configuración de la API. |
| [`Dumbo.Application`](src/Dumbo.Application) | Casos de uso y contratos para acceder a datos y servicios. |
| [`Dumbo.Domain`](src/Dumbo.Domain) | Entidades y reglas de negocio. |
| [`Dumbo.Infrastructure`](src/Dumbo.Infrastructure) | EF Core, repositorios, migraciones e integraciones externas. |
| [`Dumbo.Api.Tests`](tests/Dumbo.Api.Tests) | Pruebas de casos de uso, endpoints e integración. |

Cuando cambies una ruta, un campo JSON o un código de respuesta, actualiza el contrato y coordínalo con frontend antes de integrar. Si cambia el modelo de datos, versiona la migración de EF Core con la tarea. [Guía técnica de migraciones](../docs/GUIA_TECNICA.md#modelo-y-migraciones) · [Contratos de cuentas y clientes](../docs/CONTRATOS_CUENTAS_Y_CLIENTES.md)

## Validar antes del PR

```sh
dotnet test backend/Dumbo.sln --configuration Release --no-restore
```

Para incluir las pruebas que requieren PostgreSQL, configura `DUMBO_TEST_DATABASE` con la conexión de una base de pruebas desechable. GitHub Actions prepara esa base en CI. En el PR hacia `dev`, indica qué endpoints probaste y si hay una migración por aplicar. [Revisión y aprobaciones](../docs/REVISION_Y_APROBACIONES.md)
