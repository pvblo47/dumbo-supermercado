import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Product } from '../../../core/api/product.model';
import { CartOperation, CartService } from '../../../core/cart/cart.service';
import { AddToCart } from './add-to-cart';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 2, imageUrl: null };

@Component({ imports: [AddToCart], template: '<app-add-to-cart [product]="product()" [editing]="editing()" />' })
class Host {
  product = signal(leche);
  editing = signal(false);
}

describe('AddToCart', () => {
  const quantity = signal(0);
  const stock = signal(leche.stock);
  const signedIn = signal(true);
  const cart = {
    canUseCart: signedIn, signedIn, restoring: signal(false), busy: signal(false), loading: signal(false),
    pending: signal<CartOperation | null>(null), loadError: signal(''),
    lineFor: () => quantity() > 0 ? { availableStock: stock() } : undefined,
    quantityOf: () => quantity(),
    add: jasmine.createSpy().and.callFake(() => quantity.update(n => n + 1)),
    setQuantity: jasmine.createSpy().and.callFake((_id: number, n: number) => quantity.set(n)),
    remove: jasmine.createSpy().and.callFake(() => quantity.set(0)),
  };

  beforeEach(() => {
    quantity.set(0);
    stock.set(leche.stock);
    signedIn.set(true);
    cart.pending.set(null);
    cart.add.calls.reset();
    cart.setQuantity.calls.reset();
    cart.remove.calls.reset();
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: CartService, useValue: cart }] });
  });

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('agrega desde catálogo y muestra la cantidad confirmada', () => {
    const { fixture, el } = render();
    (el.querySelector('.add') as HTMLButtonElement).click();
    expect(cart.add).toHaveBeenCalledOnceWith(1);
    fixture.detectChanges();
    expect(el.querySelector('.qty')!.textContent).toContain('1');
  });

  it('muestra el aro solo en el producto cuya operación espera respuesta', () => {
    const { fixture, el } = render();
    cart.pending.set({ kind: 'add', productId: 2 });
    fixture.detectChanges();
    expect(el.querySelector('app-dumbo-loader')).toBeNull();
    cart.pending.set({ kind: 'add', productId: leche.id });
    fixture.detectChanges();
    expect(el.querySelector('.add app-dumbo-loader')).not.toBeNull();
    cart.pending.set(null);
    fixture.detectChanges();
    expect(el.querySelector('app-dumbo-loader')).toBeNull();
  });

  it('usa el stock del carrito y permite reducir directo a la cantidad disponible', () => {
    quantity.set(4);
    stock.set(2);
    const { fixture, el } = render();
    fixture.componentInstance.editing.set(true);
    fixture.detectChanges();
    const [less, more] = Array.from(el.querySelectorAll<HTMLButtonElement>('.stepper button'));
    expect(more.disabled).toBeTrue();
    expect(less.getAttribute('aria-label')).toBe('Ajustar a 2 unidades');
    less.click();
    expect(cart.setQuantity).toHaveBeenCalledOnceWith(1, 2);
  });

  it('lleva al login si falta sesión y el producto está disponible', () => {
    signedIn.set(false);
    const { el } = render();
    expect(el.querySelector('a.add')?.getAttribute('href')).toContain('/login?volver=');
    expect(cart.add).not.toHaveBeenCalled();
  });

  it('desactiva el producto cuando está agotado', () => {
    const { fixture, el } = render();
    fixture.componentInstance.product.set({ ...leche, stock: 0 });
    fixture.detectChanges();
    const button = el.querySelector('.add') as HTMLButtonElement;
    expect(button.disabled).toBeTrue();
    expect(button.textContent).toContain('Agotado');
  });
});
