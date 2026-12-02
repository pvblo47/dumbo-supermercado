import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Product } from '../../../core/api/product.model';
import { CART_STORAGE_KEY, CartService } from '../../../core/cart/cart.service';
import { CartPage } from './cart-page';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 5, imageUrl: null };

describe('CartPage', () => {
  beforeEach(() => {
    localStorage.removeItem(CART_STORAGE_KEY);
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });
  afterEach(() => localStorage.removeItem(CART_STORAGE_KEY));

  const render = () => {
    const fixture = TestBed.createComponent(CartPage);
    fixture.detectChanges();
    return fixture;
  };

  it('muestra el estado vacío con un enlace al catálogo', () => {
    const el = render().nativeElement as HTMLElement;
    expect(el.textContent).toContain('Aún no agregas productos');
    expect(el.querySelector('.message a')!.getAttribute('href')).toBe('/catalogo');
  });

  it('lista los productos con subtotal y total', () => {
    TestBed.inject(CartService).add(leche, 2);
    const el = render().nativeElement as HTMLElement;
    expect(el.querySelectorAll('li.line').length).toBe(1);
    expect(el.querySelector('.subtotal')!.textContent).toContain('$2.380');
    expect(el.querySelector('.row.total')!.textContent).toContain('$2.380');
  });

  it('permite eliminar un producto y vaciar el carrito', () => {
    const cart = TestBed.inject(CartService);
    cart.add(leche);
    const fixture = render();
    (fixture.nativeElement.querySelector('.remove') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(cart.count()).toBe(0);
    expect(fixture.nativeElement.textContent).toContain('Aún no agregas productos');
  });
});
