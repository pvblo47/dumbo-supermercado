import { Injectable, signal } from '@angular/core';
import { Params } from '@angular/router';

export const CATALOG_STATE_KEY = 'dumbo.catalogo';

// Recuerda la última búsqueda del catálogo para volver a ella desde la ficha.
@Injectable({ providedIn: 'root' })
export class CatalogStateService {
  private readonly state = signal<Params>(read());
  private readonly homeState = signal<Params>({});

  readonly params = this.state.asReadonly();
  readonly homeParams = this.homeState.asReadonly();
  readonly hasFilters = () => Object.keys(this.state()).length > 0;

  updateHome(params: Params) {
    this.homeState.update(current => ({ ...current, ...params }));
  }

  remember(params: Params) {
    const clean = Object.fromEntries(Object.entries(params).filter(([, value]) => value !== null && value !== undefined && value !== ''));
    this.state.set(clean);
    try {
      sessionStorage.setItem(CATALOG_STATE_KEY, JSON.stringify(clean));
    } catch {
      // Sin almacenamiento se conserva solo mientras la app siga abierta.
    }
  }
}

function read(): Params {
  try {
    const value = JSON.parse(sessionStorage.getItem(CATALOG_STATE_KEY) ?? '{}');
    return value && typeof value === 'object' && !Array.isArray(value) ? value : {};
  } catch {
    return {};
  }
}

