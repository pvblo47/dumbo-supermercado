import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CartLine, CartService } from '../../../core/cart/cart.service';
import { CartPage } from './cart-page';

const leche: CartLine = {
  productId: 1, sku: 'LAC-001', name: 'Leche entera', presentation: 'Caja 1 litro', unitPrice: 1190,
  availableStock: 0, imageUrl: null, quantity: 2, lineTotal: 2380,
};

describe('CartPage', () => {
  const lines = signal<CartLine[]>([]);
  const signedIn = signal(true);
  const cart = {
    signedIn, canUseCart: signedIn, restoring: signal(false), loading: signal(false), loadError: signal(''),
    busy: signal(false), lines, count: computed(() => lines()[0]?.quantity ?? 0),
    total: computed(() => lines()[0]?.lineTotal ?? 0),
    quantityOf: () => lines()[0]?.quantity ?? 0, lineFor: () => lines()[0],
    refresh: jasmine.createSpy(), remove: jasmine.createSpy().and.callFake(() => lines.set([])),
  };

  beforeEach(() => {
    lines.set([]);
    signedIn.set(true);
    cart.remove.calls.reset();
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: CartService, useValue: cart }] });
  });

  function render() {
    const fixture = TestBed.createComponent(CartPage);
    fixture.detectChanges();
    return fixture;
  }

  it('muestra el estado vacío con un enlace al catálogo', () => {
    const el = render().nativeElement as HTMLElement;
    expect(el.textContent).toContain('Aún no agregas productos');
    expect(el.querySelector('.message a')!.getAttribute('href')).toBe('/catalogo');
  });

  it('muestra subtotal, total y la línea agotada sin recortar la cantidad', () => {
    lines.set([leche]);
    const el = render().nativeElement as HTMLElement;
    expect(el.querySelectorAll('li.line').length).toBe(1);
    expect(el.querySelector('.subtotal')!.textContent).toContain('$2.380');
    expect(el.querySelector('.row.total')!.textContent).toContain('$2.380');
    expect(el.querySelector('.stock-warning')!.textContent).toContain('Agotado');
    expect(el.querySelector('.stepper .qty')!.textContent).toContain('2');
  });

  it('permite quitar la línea agotada', () => {
    lines.set([leche]);
    const fixture = render();
    (fixture.nativeElement.querySelector('.remove') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(cart.remove).toHaveBeenCalledOnceWith(1);
    expect(fixture.nativeElement.textContent).toContain('Aún no agregas productos');
  });

  it('ofrece un enlace de login que vuelve al carrito', () => {
    signedIn.set(false);
    const el = render().nativeElement as HTMLElement;
    expect(el.querySelector('.message a')!.getAttribute('href')).toBe('/login?volver=%2Fcarrito');
  });
});
