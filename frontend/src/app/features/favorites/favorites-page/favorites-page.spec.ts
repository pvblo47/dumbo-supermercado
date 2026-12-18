import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Product } from '../../../core/api/product.model';
import { ProductService } from '../../../core/api/product.service';
import { FAVORITES_STORAGE_KEY, FavoritesService } from '../../../core/favorites/favorites.service';
import { FavoritesPage } from './favorites-page';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 2, imageUrl: null };

describe('FavoritesPage', () => {
  let getProducts: jasmine.Spy;

  beforeEach(() => {
    localStorage.removeItem(FAVORITES_STORAGE_KEY);
    getProducts = jasmine.createSpy('getProducts').and.returnValue(of([{ ...leche, price: 1290 }]));
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), { provide: ProductService, useValue: { getProducts } }],
    });
  });
  afterEach(() => localStorage.removeItem(FAVORITES_STORAGE_KEY));

  it('invita a guardar productos cuando la lista está vacía', () => {
    const fixture = TestBed.createComponent(FavoritesPage);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Guarda lo que compras seguido');
    expect(getProducts).not.toHaveBeenCalled();
  });

  it('muestra los favoritos con el precio vigente y permite quitarlos', () => {
    TestBed.inject(FavoritesService).toggle(leche);
    const fixture = TestBed.createComponent(FavoritesPage);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.name')!.textContent).toContain('Leche entera');
    expect(el.querySelector('.price')!.textContent).toContain('1.290');

    (el.querySelector('.remove') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.textContent).toContain('Aún no guardas productos');
  });
});
