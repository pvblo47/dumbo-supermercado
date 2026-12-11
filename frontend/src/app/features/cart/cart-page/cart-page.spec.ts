import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { Product } from '../../../core/api/product.model';
import { ProductService } from '../../../core/api/product.service';
import { LoginResponse } from '../../../core/auth/account.model';
import { SessionService } from '../../../core/auth/session.service';
import { CartLine, CartService } from '../../../core/cart/cart.service';
import { CartPage } from './cart-page';

const leche: CartLine = {
  productId: 1, sku: 'LAC-001', name: 'Leche entera', presentation: 'Caja 1 litro', unitPrice: 1190,
  availableStock: 0, imageUrl: null, quantity: 2, lineTotal: 2380,
};

describe('CartPage', () => {
  const lines = signal<CartLine[]>([]);
  const signedIn = signal(true);
  const activeOrderId = signal<string | null>(null);
  const session = signal<LoginResponse | null>(null);
  let products: Product[];
  const cart = {
    signedIn, activeOrderId, canUseCart: signedIn, restoring: signal(false), loading: signal(false), loadError: signal(''),
    busy: signal(false), pending: signal(null), lines, count: computed(() => lines()[0]?.quantity ?? 0),
    total: computed(() => lines()[0]?.lineTotal ?? 0),
    quantityOf: () => lines()[0]?.quantity ?? 0, lineFor: () => lines()[0],
    refresh: jasmine.createSpy(), remove: jasmine.createSpy().and.callFake(() => lines.set([])),
  };

  beforeEach(() => {
    lines.set([]);
    signedIn.set(true);
    activeOrderId.set(null);
    session.set(null);
    products = [];
    cart.remove.calls.reset();
    TestBed.configureTestingModule({ providers: [
      provideRouter([]), { provide: CartService, useValue: cart },
      { provide: SessionService, useValue: { current: session } },
      { provide: ProductService, useValue: { getProducts: () => of(products) } },
    ] });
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
    expect(el.querySelector('[aria-current="step"]')?.textContent).toContain('Carrito');
    expect(el.querySelector('.review-link')?.getAttribute('href')).toBe('/compra/revision');
  });

  it('permite quitar la línea agotada', () => {
    lines.set([leche]);
    const fixture = render();
    (fixture.nativeElement.querySelector('.remove') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(cart.remove).toHaveBeenCalledOnceWith(1);
    expect(fixture.nativeElement.textContent).toContain('Aún no agregas productos');
  });

  it('muestra el carrito en modo consulta mientras el pedido tiene una reserva', () => {
    const orderId = '6063a986-d217-4dfc-8028-25027465d999';
    activeOrderId.set(orderId);
    lines.set([leche]);
    const el = render().nativeElement as HTMLElement;
    expect(el.querySelector('.cart-lock')?.textContent).toContain('Tienes un pedido en curso');
    expect(el.querySelector('.held-quantity')?.textContent).toContain('Cantidad 2');
    expect(el.querySelector('.remove, .clear, app-add-to-cart, app-cart-suggestions')).toBeNull();
    expect(el.querySelector('.review-link')?.getAttribute('href')).toBe(`/compra/confirmacion/${orderId}`);
  });

  it('ofrece un enlace de login que vuelve al carrito', () => {
    signedIn.set(false);
    const el = render().nativeElement as HTMLElement;
    expect(el.querySelector('.message a')!.getAttribute('href')).toBe('/login?volver=%2Fcarrito');
  });

  it('ofrece sugerencias una vez y permite cerrar el diálogo sin cambiar el carrito', () => {
    const id = crypto.randomUUID();
    session.set({ accessToken: '', expiresAt: '', tokenType: 'Bearer', account: {
      id, role: 'Client', status: 'Active', email: '', firstName: '', lastName: '', phone: '',
    } });
    const arroz: Product = { id: 2, sku: 'ARR-001', name: 'Arroz', category: 'Despensa', presentation: '1 kg', price: 1500, stock: 5, imageUrl: null };
    products = [arroz, { ...arroz, id: leche.productId, name: leche.name }, { ...arroz, id: 3, name: 'Avena', stock: 0 }];
    lines.set([leche]);
    try {
      const firstVisit = render();
      const dialog = firstVisit.nativeElement.querySelector('dialog') as HTMLDialogElement;
      expect(dialog.open).toBeTrue();
      expect(Array.from(dialog.querySelectorAll('li h3'), heading => heading.textContent)).toEqual(['Arroz']);
      const skip = dialog.querySelector<HTMLButtonElement>('.done')!;
      expect(skip.textContent).toContain('No agregar nada');
      skip.click();
      expect(dialog.open).toBeFalse();
      expect(lines()).toEqual([leche]);
      firstVisit.destroy();

      const secondVisit = render();
      const el = secondVisit.nativeElement as HTMLElement;
      expect(el.querySelector('dialog')!.open).toBeFalse();
      el.querySelector<HTMLButtonElement>('.reopen')!.click();
      expect(el.querySelector('dialog')!.open).toBeTrue();
    } finally {
      localStorage.removeItem(`dumbo.cart.suggestions:${id}`);
    }
  });
});
