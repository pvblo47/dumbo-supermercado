import { Injectable, signal } from '@angular/core';
import { Product } from '../../../core/api/product.model';

export interface QuickViewItem {
  product: Product;
  /** Posición de la categoría del producto en la rotación de tonos. */
  toneIndex: number;
}

@Injectable({ providedIn: 'root' })
export class QuickViewService {
  readonly active = signal<QuickViewItem | null>(null);
  private trigger: HTMLElement | null = null;

  open(product: Product, trigger: HTMLElement | null, toneIndex = 0) {
    if (this.active()) return;
    this.trigger = trigger;
    this.active.set({ product, toneIndex });
  }

  close(restoreFocus = true) {
    if (!this.active()) return;
    const trigger = this.trigger;
    this.trigger = null;
    this.active.set(null);
    if (restoreFocus && trigger?.isConnected) trigger.focus({ preventScroll: true });
  }
}
