import { computed, Injectable, signal } from '@angular/core';
import { Product } from '../api/product.model';

export interface CartLine {
  product: Product;
  quantity: number;
}

export const CART_STORAGE_KEY = 'dumbo.carrito';

// El carrito vive en el navegador hasta que exista la API de compras.
// Los precios y el stock se vuelven a validar en el servidor al pagar.
@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly state = signal<CartLine[]>(readStorage());

  readonly lines = this.state.asReadonly();
  readonly count = computed(() => this.state().reduce((sum, line) => sum + line.quantity, 0));
  readonly total = computed(() => this.state().reduce((sum, line) => sum + line.quantity * line.product.price, 0));

  quantityOf(productId: number): number {
    return this.state().find(line => line.product.id === productId)?.quantity ?? 0;
  }

  add(product: Product, quantity = 1) {
    this.setQuantity(product, this.quantityOf(product.id) + quantity);
  }

  setQuantity(product: Product, quantity: number) {
    const limit = Math.max(0, Math.trunc(product.stock));
    const next = Math.min(Math.max(0, Math.trunc(quantity)), limit);
    const lines = this.state().filter(line => line.product.id !== product.id);
    const index = this.state().findIndex(line => line.product.id === product.id);
    if (next > 0) lines.splice(index === -1 ? lines.length : index, 0, { product, quantity: next });
    this.commit(lines);
  }

  remove(productId: number) {
    this.commit(this.state().filter(line => line.product.id !== productId));
  }

  clear() {
    this.commit([]);
  }

  private commit(lines: CartLine[]) {
    this.state.set(lines);
    try {
      localStorage.setItem(CART_STORAGE_KEY, JSON.stringify(lines));
    } catch {
      // Sin almacenamiento (modo privado) el carrito dura lo que la pestaña.
    }
  }
}

function readStorage(): CartLine[] {
  try {
    const raw = JSON.parse(localStorage.getItem(CART_STORAGE_KEY) ?? '[]');
    if (!Array.isArray(raw)) return [];
    return raw.filter((line): line is CartLine =>
      line && typeof line.quantity === 'number' && line.quantity > 0
      && line.product && typeof line.product.id === 'number' && typeof line.product.price === 'number');
  } catch {
    return [];
  }
}

