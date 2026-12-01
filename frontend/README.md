# Frontend · Dumbo Supermercados

Aplicación web en Angular 20 con componentes standalone, signals, TypeScript y SCSS.

[Inicio del proyecto](../README.md) · [Backend](../backend/README.md) · [Contratos de API](../docs/CONTRATOS_API.md)

Si usas VS Code, puedes agregar autocompletado y diagnósticos en las plantillas de Angular. [Angular Language Service](https://marketplace.visualstudio.com/items?itemName=Angular.ng-template)

## Levantar Angular

Necesitas **Node.js 24 y npm 11**. La versión de Node del equipo está en [`.nvmrc`](../.nvmrc).

1. Usa la API local de la [guía de backend](../backend/README.md#ejecutar-la-api) o inicia `docker compose up --build -d api` desde la raíz. Si la base es nueva, completa antes el [paso de migraciones y datos](../backend/README.md#preparar-postgresql).
2. Desde otra terminal, en la raíz del proyecto:

   ```sh
   cd frontend
   npm ci
   npm start
   ```

3. Abre [Angular en el puerto 4200](http://localhost:4200). El [proxy local](proxy.conf.json) dirige `/api` a `http://127.0.0.1:5080`. Si trabajas con otro puerto de API, ajusta el destino de tu proxy local y reinicia `npm start`.

Vuelve a ejecutar `npm ci` cuando cambien las dependencias o prepares una copia nueva del proyecto.

## Dónde hacer cada cambio

| Carpeta o archivo | Qué contiene |
| --- | --- |
| [`src/app/features/`](src/app/features) | Pantallas y componentes de inicio, catálogo y estado del sistema. |
| [`src/app/core/api/`](src/app/core/api) | Servicios HTTP, modelos de respuesta y tratamiento de errores. |
| [`src/app/shared/`](src/app/shared) | Código reutilizable, como iconos y formato de precios. |
| [`src/app/app.routes.ts`](src/app/app.routes.ts) | Rutas de navegación de Angular. |
| [`src/styles.scss`](src/styles.scss) | Estilos globales de la aplicación. |

El [mockup de Dumbo](https://mockup-dumbo.vercel.app/) es la referencia visual. Usa datos de la API en las pantallas y deja los datos simulados en las pruebas. Si necesitas un campo o una ruta nueva, acuerda el contrato con backend antes de integrar. Los permisos se validan en la API.

## Probar y revisar

| Comando en `frontend/` | Qué hace |
| --- | --- |
| `npm run build` | Compila la versión de producción en `dist/dumbo-web/browser/`. |
| `npm run test:ci` | Ejecuta una vez las pruebas con Chrome Headless. Requiere Chrome o Chromium. |

En los cambios de catálogo, prueba `/catalogo` y la ficha `/catalogo/producto/:id`. Revisa también qué pasa con una lista vacía o cuando la API se cae. Si ves un error de conexión, comprueba primero [`/api/products` en el puerto 5080](http://localhost:5080/api/products).

Al abrir el PR hacia `dev`, indica las pantallas que cambiaste y cómo las probaste. Si el cambio es visual, adjunta una captura. [Flujo de revisión y aprobaciones](../docs/REVISION_Y_APROBACIONES.md)
