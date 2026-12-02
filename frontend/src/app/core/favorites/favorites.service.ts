import { computed, Injectable, signal } from '@angular/core';
import { Product } from '../api/product.model';

export const FAVORITES_STORAGE_KEY = 'dumbo.favoritos';

// Mientras no exista la API de favoritos la lista se guarda en el navegador.
// Cuando llegue la sesión, basta con sincronizar `ids()` con el backend al iniciar sesión.
@Injectable({ providedIn: 'root' })
export class FavoritesService {
  private readonly state = signal<Product[]>(readStorage());

  readonly items = this.state.asReadonly();
  readonly count = computed(() => this.state().length);
  readonly ids = computed(() => new Set(this.state().map(product => product.id)));

  has(productId: number): boolean {
    return this.ids().has(productId);
  }

  toggle(product: Product): boolean {
    if (this.has(product.id)) {
      this.remove(product.id);
      return false;
    }
    this.commit([product, ...this.state()]);
    return true;
  }

  remove(productId: number) {
    this.commit(this.state().filter(product => product.id !== productId));
  }

  clear() {
    this.commit([]);
  }

  /** Reemplaza las copias guardadas por los datos vigentes del catálogo (precio, stock, foto). */
  refresh(catalog: Product[]) {
    const current = new Map(catalog.map(product => [product.id, product]));
    const next = this.state().map(saved => current.get(saved.id) ?? saved);
    if (next.some((product, i) => product !== this.state()[i])) this.commit(next);
  }

  private commit(items: Product[]) {
    this.state.set(items);
    try {
      localStorage.setItem(FAVORITES_STORAGE_KEY, JSON.stringify(items));
    } catch {
      // Sin almacenamiento (modo privado) los favoritos duran lo que la pestaña.
    }
  }
}

function readStorage(): Product[] {
  try {
    const raw = JSON.parse(localStorage.getItem(FAVORITES_STORAGE_KEY) ?? '[]');
    if (!Array.isArray(raw)) return [];
    return raw.filter((item): item is Product =>
      item && typeof item.id === 'number' && typeof item.name === 'string' && typeof item.price === 'number');
  } catch {
    return [];
  }
}
