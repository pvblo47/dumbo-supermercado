import { TestBed } from '@angular/core/testing';
import { Product } from '../api/product.model';
import { FAVORITES_STORAGE_KEY, FavoritesService } from './favorites.service';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 5, imageUrl: null };
const pan: Product = { id: 2, sku: 'PAN-001', name: 'Pan molde', category: 'Panadería', presentation: 'Bolsa 500 g', price: 1990, stock: 3, imageUrl: null };

describe('FavoritesService', () => {
  beforeEach(() => localStorage.removeItem(FAVORITES_STORAGE_KEY));
  afterEach(() => localStorage.removeItem(FAVORITES_STORAGE_KEY));

  it('agrega y quita un producto con el mismo botón', () => {
    const favorites = TestBed.inject(FavoritesService);
    expect(favorites.toggle(leche)).toBeTrue();
    expect(favorites.has(1)).toBeTrue();
    expect(favorites.toggle(leche)).toBeFalse();
    expect(favorites.count()).toBe(0);
  });

  it('deja el último guardado primero y lo conserva en el navegador', () => {
    const favorites = TestBed.inject(FavoritesService);
    favorites.toggle(leche);
    favorites.toggle(pan);
    expect(favorites.items().map(p => p.id)).toEqual([2, 1]);
    const saved = JSON.parse(localStorage.getItem(FAVORITES_STORAGE_KEY)!);
    expect(saved.map((p: Product) => p.id)).toEqual([2, 1]);
  });

  it('actualiza precio y stock con los datos del catálogo', () => {
    const favorites = TestBed.inject(FavoritesService);
    favorites.toggle(leche);
    favorites.refresh([{ ...leche, price: 1290, stock: 0 }]);
    expect(favorites.items()[0].price).toBe(1290);
    expect(favorites.items()[0].stock).toBe(0);
  });

  it('ignora datos guardados que no son válidos', () => {
    localStorage.setItem(FAVORITES_STORAGE_KEY, '{"roto": true}');
    expect(TestBed.inject(FavoritesService).count()).toBe(0);
  });
});
