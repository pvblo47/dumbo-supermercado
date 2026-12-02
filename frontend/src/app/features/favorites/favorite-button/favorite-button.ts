import { Component, computed, inject, input } from '@angular/core';
import { Product } from '../../../core/api/product.model';
import { FavoritesService } from '../../../core/favorites/favorites.service';

@Component({
  selector: 'app-favorite-button',
  template: `
    <button type="button" [class.on]="active()" [attr.aria-pressed]="active()" (click)="toggle($event)"
      [attr.aria-label]="(active() ? 'Quitar de favoritos ' : 'Guardar en favoritos ') + product().name"
      [attr.title]="active() ? 'Quitar de favoritos' : 'Guardar en favoritos'">
      <svg viewBox="0 0 24 24" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d="M12 20s-7.5-4.6-9.2-9.4C1.6 7.2 3.8 4 7.2 4c2 0 3.5 1.1 4.8 2.8C13.3 5.1 14.8 4 16.8 4c3.4 0 5.6 3.2 4.4 6.6C19.5 15.4 12 20 12 20Z" />
      </svg>
      @if (label()) { <span class="text">{{ active() ? 'En favoritos' : 'Guardar' }}</span> }
    </button>
  `,
  styleUrl: './favorite-button.scss',
  host: { '[class.with-label]': 'label()', '[class.large]': 'size() === "large"' },
})
export class FavoriteButton {
  private readonly favorites = inject(FavoritesService);

  readonly product = input.required<Product>();
  readonly label = input(false);
  readonly size = input<'small' | 'large'>('small');

  readonly active = computed(() => this.favorites.ids().has(this.product().id));

  toggle(event: Event) {
    event.stopPropagation();
    this.favorites.toggle(this.product());
  }
}
