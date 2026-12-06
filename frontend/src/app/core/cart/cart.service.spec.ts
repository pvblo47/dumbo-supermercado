import { TestBed } from '@angular/core/testing';
import { Product } from '../api/product.model';
import { CART_STORAGE_KEY, CartService } from './cart.service';

const leche: Product = { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 3, imageUrl: null };
const pan: Product = { id: 2, sku: 'PAN-002', name: 'Marraqueta', category: 'Panadería', presentation: 'Kilo', price: 2100, stock: 10, imageUrl: null };

describe('CartService', () => {
  let cart: CartService;

  beforeEach(() => {
    localStorage.removeItem(CART_STORAGE_KEY);
    cart = TestBed.inject(CartService);
  });

  afterEach(() => localStorage.removeItem(CART_STORAGE_KEY));

  it('suma cantidades y calcula el total', () => {
    cart.add(leche);
    cart.add(leche);
    cart.add(pan);
    expect(cart.quantityOf(1)).toBe(2);
    expect(cart.count()).toBe(3);
    expect(cart.total()).toBe(2 * 1190 + 2100);
  });

  it('no supera el stock ni agrega productos sin stock', () => {
    cart.add(leche, 10);
    expect(cart.quantityOf(1)).toBe(3);
    cart.add({ ...pan, stock: 0 });
    expect(cart.quantityOf(2)).toBe(0);
    expect(cart.lines().length).toBe(1);
  });

  it('quita la línea al dejar la cantidad en cero y mantiene el orden', () => {
    cart.add(leche);
    cart.add(pan);
    cart.setQuantity(leche, 2);
    expect(cart.lines().map(line => line.product.id)).toEqual([1, 2]);
    cart.setQuantity(leche, 0);
    expect(cart.lines().map(line => line.product.id)).toEqual([2]);
    cart.remove(2);
    expect(cart.count()).toBe(0);
  });

  it('guarda el carrito en el navegador y lo recupera', () => {
    cart.add(pan, 2);
    const stored = JSON.parse(localStorage.getItem(CART_STORAGE_KEY)!);
    expect(stored[0].quantity).toBe(2);
    TestBed.resetTestingModule();
    expect(TestBed.inject(CartService).quantityOf(2)).toBe(2);
  });

  it('ignora datos guardados inválidos', () => {
    localStorage.setItem(CART_STORAGE_KEY, '{malo');
    TestBed.resetTestingModule();
    expect(TestBed.inject(CartService).count()).toBe(0);
  });
});
