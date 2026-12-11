import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed, fakeAsync, flushMicrotasks } from '@angular/core/testing';
import { LoginResponse } from '../auth/account.model';
import { SessionService } from '../auth/session.service';
import { CartLine, CartService } from './cart.service';

const client: LoginResponse = {
  accessToken: 'client-a', tokenType: 'Bearer', expiresAt: '2030-01-01T00:00:00Z',
  account: { id: 'a', email: 'a@example.test', firstName: 'Ana', lastName: 'Pérez', phone: '', role: 'Client', status: 'Active' },
};
const leche: CartLine = {
  productId: 1, sku: 'L1', name: 'Leche entera', presentation: '1 L', imageUrl: null,
  availableStock: 3, unitPrice: 1190, quantity: 2, lineTotal: 2380,
};
const empty = { items: [], itemCount: 0, total: 0, currency: 'CLP' };

describe('CartService', () => {
  const account = signal<LoginResponse | null>(null);
  let cart: CartService;
  let http: HttpTestingController;

  beforeEach(() => {
    account.set(null);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(),
        { provide: SessionService, useValue: { current: account, restoring: signal(false), signOut: () => account.set(null) } },
      ],
    });
    cart = TestBed.inject(CartService);
    http = TestBed.inject(HttpTestingController);
    TestBed.tick();
  });

  afterEach(() => http.verify());

  async function startCart(items: CartLine[] = []) {
    account.set(client);
    TestBed.tick();
    const get = http.expectOne({ url: '/api/cart', method: 'GET' });
    expect(get.request.headers.get('Authorization')).toBe('Bearer client-a');
    get.flush({ ...empty, items, total: items[0]?.lineTotal ?? 0, itemCount: items[0]?.quantity ?? 0 });
    await Promise.resolve();
    await Promise.resolve();
  }

  it('requiere sesión de cliente para consultar o modificar el carrito', async () => {
    await cart.add(1);
    http.expectNone('/api/cart/items');
    account.set({ ...client, account: { ...client.account, role: 'Worker' } });
    TestBed.tick();
    expect(cart.signedIn()).toBeTrue();
    expect(cart.canUseCart()).toBeFalse();
    http.expectNone('/api/cart');
  });

  it('usa el precio, stock, subtotal y total que devuelve la API después de agregar', async () => {
    await startCart();
    const pending = cart.add(1, 2);
    expect(cart.busy()).toBeTrue();
    const add = http.expectOne({ url: '/api/cart/items', method: 'POST' });
    expect(add.request.body).toEqual({ productId: 1, quantity: 2 });
    add.flush({ items: [leche], itemCount: 2, total: 2380, currency: 'CLP' });
    await pending;
    expect(cart.lines()).toEqual([leche]);
    expect(cart.count()).toBe(2);
    expect(cart.total()).toBe(2380);
  });

  it('reemplaza cantidades con PUT y quita la línea con DELETE', async () => {
    await startCart([leche]);
    const change = cart.setQuantity(1, 1);
    const put = http.expectOne({ url: '/api/cart/items/1', method: 'PUT' });
    expect(put.request.body).toEqual({ quantity: 1 });
    put.flush({ items: [{ ...leche, quantity: 1, lineTotal: 1190 }], itemCount: 1, total: 1190, currency: 'CLP' });
    await change;
    const removing = cart.remove(1);
    http.expectOne({ url: '/api/cart/items/1', method: 'DELETE' }).flush(empty);
    await removing;
    expect(cart.count()).toBe(0);
  });

  it('consulta el estado actualizado tras un conflicto de stock sin repetir el POST', fakeAsync(() => {
    void startCart([leche]);
    flushMicrotasks();
    void cart.add(1);
    http.expectOne({ url: '/api/cart/items', method: 'POST' }).flush(
      { code: 'INSUFFICIENT_STOCK', title: 'La cantidad seleccionada supera el stock disponible' },
      { status: 409, statusText: 'Conflict' },
    );
    flushMicrotasks();
    http.expectOne({ url: '/api/cart', method: 'GET' }).flush({
      items: [{ ...leche, availableStock: 0 }], itemCount: 2, total: 2380, currency: 'CLP',
    });
    flushMicrotasks();
    expect(cart.lineFor(1)?.availableStock).toBe(0);
    expect(cart.quantityOf(1)).toBe(2);
    expect(cart.notice()?.kind).toBe('error');
    http.expectNone('/api/cart/items');
  }));

  it('descarta la respuesta de un carrito si cambia la sesión mientras carga', async () => {
    account.set(client);
    TestBed.tick();
    const first = http.expectOne('/api/cart');
    account.set({ ...client, accessToken: 'client-b', account: { ...client.account, id: 'b' } });
    TestBed.tick();
    const second = http.expectOne('/api/cart');
    expect(second.request.headers.get('Authorization')).toBe('Bearer client-b');
    second.flush(empty);
    first.flush({ items: [leche], itemCount: 2, total: 2380, currency: 'CLP' });
    await Promise.resolve();
    expect(cart.lines()).toEqual([]);
  });
});
