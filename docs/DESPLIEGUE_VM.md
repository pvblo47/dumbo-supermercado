# Despliegue en tres VM

**Definición confirmada el 11 de noviembre de 2026:** frontend, backend y PostgreSQL deben desplegarse en máquinas virtuales distintas. El Compose de la raíz sirve para desarrollo y pruebas locales; no acredita este despliegue.

| Máquina Ubuntu Server | Qué ejecuta | Configuración |
| --- | --- | --- |
| VM frontend | Nginx sirve el build Angular y dirige `/api` al backend. Angular se ejecuta en el navegador. | [vm-frontend](../deploy/vm-frontend/compose.yaml) |
| VM backend | Una API .NET con sus cuatro capas internas. | [vm-backend](../deploy/vm-backend/compose.yaml) |
| VM base de datos | PostgreSQL con volumen persistente. | [vm-db](../deploy/vm-db/compose.yaml) |

```mermaid
flowchart LR
    U[Navegador] -->|HTTP de laboratorio; HTTPS pendiente| F
    subgraph VF[VM frontend]
        F[Nginx y archivos Angular]
    end
    subgraph VA[VM backend]
        A[API .NET: Api, Application, Domain e Infrastructure]
    end
    subgraph VD[VM base de datos]
        D[(PostgreSQL y volumen)]
    end
    F -->|HTTP privado /api| A
    A -->|TCP privado 5432| D
```

## Preparación

1. Confirmar IP privadas, conectividad entre las tres VM y acceso de administración. En el laboratorio verificado se usan frontend `192.168.56.11`, backend `192.168.56.12` y PostgreSQL `192.168.56.13`.
2. Publicar imágenes versionadas de frontend y API mediante el [CI de Docker Hub](PUBLICACION_DOCKERHUB.md), con su token configurado y el PR integrado en `main`. La publicación y el despliegue manual ya se comprobaron. La [guía de Watchtower](WATCHTOWER.md) describe los overrides opcionales y la demostración pendiente de actualización automática.
3. En cada VM, copiar solo su carpeta de `deploy/vm-*`, renombrar `.env.example` a `.env` y completar los valores vacíos. No compartir archivos con claves en Git.

| Archivo de configuración | Valores necesarios |
| --- | --- |
| Frontend | `FRONTEND_IMAGE`, `FRONTEND_BIND_ADDRESS` y `API_UPSTREAM`. |
| Backend | `BACKEND_IMAGE`, `BACKEND_BIND_ADDRESS` , `DB_CONNECTION_STRING` y `JWT_KEY`. |
| Base de datos | `DB_BIND_ADDRESS`, base, usuario y `POSTGRES_PASSWORD`. |

`API_UPSTREAM` debe ser `http://IP_PRIVADA_VM_BACKEND:8080`, sin `/` final. `DB_CONNECTION_STRING` usa como Host la IP o DNS privado de la VM de BD; no `localhost` ni el nombre Docker `db` de otra máquina.

## Orden de arranque

Desde la carpeta correspondiente de cada VM:

```sh
docker compose --env-file .env pull
docker compose --env-file .env up -d
docker compose --env-file .env ps
```

Arrancar **BD → backend → frontend**. Las redes de Compose pertenecen a cada host; no ofrecen descubrimiento automático entre VM. No se usa `depends_on` para prometer disponibilidad de servicios de otra máquina.

## Comunicación y comprobación

| Origen | Destino | Acceso esperado |
| --- | --- | --- |
| Navegador | VM frontend | Puerto web; HTTPS al preparar el entorno operativo. |
| VM frontend | VM backend | HTTP al puerto privado de API, inicialmente 8080. |
| VM backend | VM BD | TCP al puerto privado PostgreSQL, inicialmente 5432. |

Configurar las reglas de red del laboratorio para permitir estos recorridos, sin publicar API o PostgreSQL directamente a Internet. El frontend no recibe credenciales de la base ni abre conexiones SQL.

Comprobar `/api/health` y `/api/health/ready` **a través de la dirección web de la VM frontend**: el primero valida el proxy hasta la API; el segundo añade conexión a la BD. Un 200 de conectividad no demuestra migraciones o RF completos.

## DEV/PROD y pendientes

Para el Hito 3, queda pendiente configurar y comprobar la réplica de PostgreSQL en el notebook. Antes de aplicar nuevas migraciones en `Dumbo-BD`, generar un respaldo actualizado de `dumbo` y comprobar que se puede restaurar en una base de prueba. El respaldo previo sirve como referencia de la ejecución anterior.

La nueva API requiere las migraciones del checkout antes de arrancar. El orden, los permisos y la configuración del retorno HTTPS se detallan en el [plan de Webpay](PLAN_WEBPAY.md#verificación-y-despliegue).

Las tres VM son un reparto por servicio; no equivalen a VM DEV y VM PROD. Mantener por ambiente imágenes, configuración, claves, puertos y volúmenes separados. Para PROD, cambiar también `APP_ENVIRONMENT` a `Production` en la VM backend y los nombres de proyecto de sus archivos locales. Este acuerdo no exige por sí solo seis VM: la infraestructura disponible y el aislamiento entre ambientes deben concretarse con el profesor.

Los Compose base requieren arranque manual. Los overrides de Watchtower permiten seguir nuevas publicaciones de frontend y API; no actualizan PostgreSQL ni ejecutan migraciones. Estas plantillas no configuran HTTPS, usuarios SQL de ejecución, respaldos o aislamiento de red. No incluyen todavía almacenamiento de imágenes de producto, worker de reportes ni base analítica. Sus ubicaciones y recursos se resolverán al implementar esos módulos, conservando la separación confirmada de frontend, API y PostgreSQL.

La imagen frontend admite el backend privado con `API_UPSTREAM`, usando el [mecanismo de plantillas de la imagen oficial Nginx](https://github.com/nginx/docker-nginx/blob/master/entrypoint/20-envsubst-on-templates.sh). La red entre máquinas debe configurarse aparte de las [redes locales de Compose](https://docs.docker.com/compose/how-tos/networking/).
