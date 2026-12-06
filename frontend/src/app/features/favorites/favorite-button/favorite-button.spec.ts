import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Product } from '../../../core/api/product.model';
import { FAVORITES_STORAGE_KEY, FavoritesService } from '../../../core/favorites/favorites.service';
import { FavoriteButton } from './favorite-button';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 2, imageUrl: null };

@Component({ imports: [FavoriteButton], template: '<div (click)="outer = outer + 1"><app-favorite-button [product]="product()" /></div>' })
class Host { product = signal(leche); outer = 0; }

describe('FavoriteButton', () => {
  beforeEach(() => localStorage.removeItem(FAVORITES_STORAGE_KEY));
  afterEach(() => localStorage.removeItem(FAVORITES_STORAGE_KEY));

  it('marca el producto como favorito sin activar el clic de la tarjeta', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const button = fixture.nativeElement.querySelector('button') as HTMLButtonElement;
    expect(button.getAttribute('aria-pressed')).toBe('false');

    button.click();
    fixture.detectChanges();

    expect(TestBed.inject(FavoritesService).has(1)).toBeTrue();
    expect(button.getAttribute('aria-pressed')).toBe('true');
    expect(button.getAttribute('aria-label')).toContain('Quitar de favoritos');
    expect(fixture.componentInstance.outer).toBe(0);
  });
});
