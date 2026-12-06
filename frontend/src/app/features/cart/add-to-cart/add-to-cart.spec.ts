import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Product } from '../../../core/api/product.model';
import { CART_STORAGE_KEY, CartService } from '../../../core/cart/cart.service';
import { AddToCart } from './add-to-cart';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 2, imageUrl: null };

@Component({ imports: [AddToCart], template: '<app-add-to-cart [product]="product()" />' })
class Host { product = signal(leche); }

describe('AddToCart', () => {
  beforeEach(() => localStorage.removeItem(CART_STORAGE_KEY));
  afterEach(() => localStorage.removeItem(CART_STORAGE_KEY));

  const render = () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const click = (selector: string, index = 0) => {
      (el.querySelectorAll(selector)[index] as HTMLButtonElement).click();
      fixture.detectChanges();
    };
    return { fixture, el, click };
  };

  it('agrega el producto y cambia a un selector de cantidad', () => {
    const { el, click } = render();
    expect(el.querySelector('.add')!.textContent).toContain('Agregar');
    click('.add');
    expect(TestBed.inject(CartService).quantityOf(1)).toBe(1);
    expect(el.querySelector('.qty')!.textContent).toContain('1');
  });

  it('no deja pasar el stock y quita el producto al bajar a cero', () => {
    const { el, click } = render();
    click('.add');
    click('.stepper button', 1);
    expect(el.querySelector('.qty')!.textContent).toContain('2');
    expect((el.querySelectorAll('.stepper button')[1] as HTMLButtonElement).disabled).toBeTrue();
    click('.stepper button', 0);
    click('.stepper button', 0);
    expect(TestBed.inject(CartService).quantityOf(1)).toBe(0);
    expect(el.querySelector('.add')).not.toBeNull();
  });

  it('se desactiva cuando no hay stock', () => {
    const { fixture, el } = render();
    fixture.componentInstance.product.set({ ...leche, stock: 0 });
    fixture.detectChanges();
    const button = el.querySelector('.add') as HTMLButtonElement;
    expect(button.disabled).toBeTrue();
    expect(button.textContent).toContain('Sin stock');
  });
});
