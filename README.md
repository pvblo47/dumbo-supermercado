# Dumbo Supermercados

Sistema para un supermercado en línea. El proyecto reúne el catálogo público, las cuentas de clientes y las herramientas de gestión de la tienda.

![Angular 20](https://img.shields.io/badge/Angular-20-B91C4A?style=for-the-badge&logo=angular&logoColor=white)
![ASP.NET Core 10](https://img.shields.io/badge/ASP.NET_Core-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Entity Framework Core 10](https://img.shields.io/badge/EF_Core-10-6843B5?style=for-the-badge)
![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17-336791?style=for-the-badge&logo=postgresql&logoColor=white)
![Docker Compose](https://img.shields.io/badge/Docker-Compose-1764B8?style=for-the-badge&logo=docker&logoColor=white)
![GitHub Actions](https://img.shields.io/badge/GitHub-Actions-254B76?style=for-the-badge&logo=githubactions&logoColor=white)

[Arranque rápido](#arranque-rápido) · [Frontend](frontend/README.md) · [Backend](backend/README.md) · [Documentación](docs/README.md)

## Integrantes del equipo

- **Pablo Bravo** · Coordinación del proyecto y apoyo en frontend y backend
- **Juan Tapia** · Scrum Master y reportes
- **Alonso Rojas** · Frontend y QA
- **Leonardo Pinto** · Backend
- **Gustavo Miles** · Modelo de datos y reportes

## Estructura del proyecto

```text
dumbo-supermercado/
├── frontend/          Aplicación web Angular
├── backend/           API, lógica de negocio, persistencia y pruebas
├── deploy/            Configuración de las VM y datos de demostración
├── docs/              Requisitos, arquitectura y guías del equipo
├── .github/           CI y configuración del flujo de revisión
└── compose.yaml       Arranque local de la aplicación completa
```

## Requisitos previos

| Herramienta | Cuándo la necesitas |
| --- | --- |
| [Git](https://git-scm.com/downloads/) | Clonar el repositorio y trabajar en una rama. |
| [Docker Desktop](https://docs.docker.com/desktop/) | Levantar la aplicación completa o solo PostgreSQL. |
| [SDK de .NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) | Desarrollar la API y aplicar migraciones locales. |
| [Node.js 24](https://nodejs.org/en/blog/release/v24.15.0) y npm 11 | Desarrollar y probar Angular. |

Herramientas opcionales para editar código y probar endpoints. [Visual Studio Code](https://code.visualstudio.com/download) · [Postman](https://www.postman.com/downloads/)

## Arranque rápido

Para probar lo integrado en `dev`, abre Docker Desktop y ejecuta en PowerShell:

```powershell
git clone --branch dev https://github.com/pvblo47/dumbo-supermercado.git
cd dumbo-supermercado
Copy-Item .env.example .env
```

Guarda una contraseña local en `POSTGRES_PASSWORD` dentro de `.env`. En Linux o macOS, usa `cp .env.example .env` para copiar la plantilla. Si ya tienes un `.env`, reutilízalo y conserva sus valores. Mantén ese archivo fuera de Git.

```sh
docker compose up --build -d
```

Abre [la aplicación](http://localhost:8080). Si PostgreSQL está vacío, aplica las migraciones con el SDK de .NET 10 antes de probar el catálogo. También puedes cargar productos de demostración. [Preparar PostgreSQL](backend/README.md#preparar-postgresql)

`docker compose down` detiene el entorno y conserva los datos. Para reconstruir las imágenes tras cambiar el código, vuelve a ejecutar el comando de arranque.

## Trabajar en el proyecto

| Si vas a trabajar en… | Empieza aquí |
| --- | --- |
| Pantallas, estilos o integración con la API | [Guía de frontend](frontend/README.md) |
| Endpoints, reglas de negocio o cambios de datos | [Guía de backend](backend/README.md) |
| Entornos locales, puertos o configuración DEV/PROD | [Guía técnica](docs/GUIA_TECNICA.md) |

El flujo del equipo es **rama de trabajo → PR a `dev` → PR de `dev` a `main`**. Actualiza tu rama antes de empezar, describe qué probaste en el PR y espera la revisión de otro integrante y el CI. Al integrar, usa **Create a merge commit** y conserva las ramas permanentes. [Flujo de revisión y aprobaciones](docs/REVISION_Y_APROBACIONES.md)

## Arquitectura y despliegue

El despliegue del proyecto usa tres VM para **frontend**, **API** y **PostgreSQL**. Nginx sirve Angular y dirige las solicitudes de `/api` a la API. GitHub Actions valida los cambios y la publicación de imágenes se ejecuta desde `main`. [Guía de despliegue](docs/DESPLIEGUE_VM.md) · [Docker Hub](docs/PUBLICACION_DOCKERHUB.md) · [Watchtower](docs/WATCHTOWER.md)

- [Requisitos del sistema (ERS)](docs/ERS.md) · [Estado frente al ERS](docs/VALIDACION_ERS.md)
- [Arquitectura C4](docs/ARQUITECTURA_C4.md) · [Capas y dependencias](docs/ARQUITECTURA.md)
- [Contratos de API](docs/CONTRATOS_API.md) · [Índice de documentación](docs/README.md)
