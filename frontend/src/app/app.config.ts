import { provideHttpClient } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners, provideZoneChangeDetection } from '@angular/core';
import { ActivatedRouteSnapshot, provideRouter, withInMemoryScrolling, withViewTransitions } from '@angular/router';

import { routes } from './app.routes';
import { prefersReducedMotion } from './shared/motion';

export const appConfig: ApplicationConfig = {
  providers: [
    provideHttpClient(),
    provideBrowserGlobalErrorListeners(),
    provideZoneChangeDetection({ eventCoalescing: true }),
    // Cada página nueva parte desde arriba; al volver atrás se recupera la posición anterior.
    provideRouter(routes, withInMemoryScrolling({ scrollPositionRestoration: 'enabled' }), withViewTransitions({
      skipInitialTransition: true,
      // Con movimiento reducido la página cambia sin animación.
      // Tampoco se anima un cambio que solo toca los filtros de la misma página.
      onViewTransitionCreated: ({ transition, from, to }) => {
        if (prefersReducedMotion() || samePage(from, to)) transition.skipTransition();
      },
    })),
  ]
};

function deepest(route: ActivatedRouteSnapshot): ActivatedRouteSnapshot {
  return route.firstChild ? deepest(route.firstChild) : route;
}

function samePage(from: ActivatedRouteSnapshot, to: ActivatedRouteSnapshot): boolean {
  const a = deepest(from);
  const b = deepest(to);
  return a.routeConfig === b.routeConfig && JSON.stringify(a.params) === JSON.stringify(b.params);
}
