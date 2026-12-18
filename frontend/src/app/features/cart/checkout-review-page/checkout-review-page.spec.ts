import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { fakeAsync, flushMicrotasks, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { LoginResponse } from '../../../core/auth/account.model';
import { SessionService } from '../../../core/auth/session.service';
import { CheckoutReviewService } from '../../../core/cart/checkout-review.service';
import { CheckoutReviewPage } from './checkout-review-page';

const url = '/api/checkout/review';
const account: LoginResponse = {
  accessToken: 'demo-token', tokenType: 'Bearer', expiresAt: '2030-01-01T00:00:00Z',
  account: { id: '1', email: 'demo@example.test', firstName: 'Demo', lastName: 'Dumbo',
    phone: '+56912345678', role: 'Client', status: 'Active' },
};
const line = {
  productId: 4, sku: 'DEMO-PAN', name: 'Pan integral', presentation: '500 g', imageUrl: null,
  unitPrice: 2990, quantity: 3, availableStock: 12, lineTotal: 8970,
};

describe('CheckoutReviewPage', () => {
  const current = signal<LoginResponse | null>(null);
  let http: HttpTestingController;

  beforeEach(() => {
    current.set(null);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: SessionService, useValue: { current, restoring: signal(false), signOut: () => current.set(null) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function render(owner: LoginResponse | null = account) {
    current.set(owner);
    const fixture = TestBed.createComponent(CheckoutReviewPage);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('ofrece iniciar sesión sin consultar la API cuando se abre como visitante', () => {
    const { element } = render(null);
    expect(element.querySelector('a.primary')?.getAttribute('href')).toBe('/login?volver=%2Fcompra%2Frevision');
    http.expectNone(url);
  });

  it('envía el token del cliente y muestra el total revisado entregado por la API', () => {
    const { fixture, element } = render();
    expect(element.textContent).toContain('Estamos comprobando');
    const request = http.expectOne({ method: 'GET', url });
    expect(request.request.headers.get('Authorization')).toBe('Bearer demo-token');
    request.flush({ canProceed: true, issue: null, cart: { items: [line], total: 8970, itemCount: 3, currency: 'CLP' } });
    fixture.detectChanges();
    expect(element.querySelector('.row.total')?.textContent).toContain('$8.970');
    expect(element.textContent).toContain('Pan integral');
    expect(element.textContent).toContain('Hay stock');
    expect(element.querySelector('[aria-current="step"]')?.textContent).toContain('Datos y pago');
    expect(element.querySelector('.customer-grid')?.textContent).toContain('Demo Dumbo');
    expect(element.querySelector('.customer-grid')?.textContent).toContain('demo@example.test');
    expect(element.querySelector('.customer-grid')?.textContent).toContain('+56912345678');
    expect(element.querySelector<HTMLButtonElement>('.payment-button')?.disabled).toBeTrue();
  });

  it('presenta el stock vigente y conserva la cantidad solicitada cuando hay un faltante', () => {
    const { fixture, element } = render();
    http.expectOne(url).flush({
      canProceed: false,
      issue: { code: 'INSUFFICIENT_STOCK', message: 'Uno o más productos no cuentan con stock suficiente' },
      cart: { items: [{ ...line, availableStock: 1 }], itemCount: 3, total: 8970, currency: 'CLP' },
    });
    fixture.detectChanges();
    expect(element.querySelector('[role=alert]')?.textContent).toContain('no cuentan con stock');
    expect(element.querySelector('.stock-warning')?.textContent).toContain('Stock disponible: 1');
    expect(element.querySelector('.qty')?.textContent).toMatch(/3\s*×\s*unidades de/);
    expect(element.querySelector('.edit-link')?.getAttribute('href')).toBe('/carrito');
    expect(element.querySelector<HTMLButtonElement>('.payment-button')?.disabled).toBeTrue();
  });

  it('crea el pedido al confirmar el total y deja el estado en el historial antes de abrir Webpay', fakeAsync(() => {
    const { fixture, element } = render();
    const submit = spyOn(TestBed.inject(CheckoutReviewService), 'submitPayment');
    const navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    const orderId = '6063a986-d217-4dfc-8028-25027465d999';
    const payment = { token: 'sandbox-token', url: 'https://webpay3gint.transbank.cl/webpayserver/initTransaction' };
    http.expectOne(url).flush({
      canProceed: true, issue: null, paymentEnabled: true, activeOrderId: null,
      cart: { items: [line], total: 8970, itemCount: 3, currency: 'CLP' },
    });
    fixture.detectChanges();
    const button = element.querySelector<HTMLButtonElement>('.checkout-block > button.primary')!;
    const dialog = element.querySelector('dialog')!;
    button.click();
    expect(dialog.open).toBeTrue();
    expect(dialog.textContent).toContain('$8.970 CLP');
    http.expectNone('/api/checkout/orders');
    dialog.querySelector<HTMLButtonElement>('button:not(.primary)')!.click();
    http.expectNone('/api/checkout/orders');

    button.click();
    dialog.querySelector<HTMLButtonElement>('button.primary')!.click();
    const reserve = http.expectOne({ method: 'POST', url: '/api/checkout/orders' });
    expect(reserve.request.body).toEqual({ confirmedTotal: 8970 });
    expect(reserve.request.headers.get('Authorization')).toBe('Bearer demo-token');
    reserve.flush({ orderId });
    http.expectOne({ method: 'POST', url: `/api/checkout/orders/${orderId}/webpay` }).flush(payment);
    expect(navigate).toHaveBeenCalledOnceWith(['/compra/confirmacion', orderId]);
    expect(submit).not.toHaveBeenCalled();
    flushMicrotasks();
    expect(submit).toHaveBeenCalledOnceWith(payment, orderId);
  }));

  it('permite reintentar una consulta fallida y muestra el carrito vacío si corresponde', () => {
    const { fixture, element } = render();
    http.expectOne(url).flush(null, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    (element.querySelector('button.primary') as HTMLButtonElement).click();
    fixture.detectChanges();
    http.expectOne(url).flush({
      canProceed: false, issue: { code: 'CART_EMPTY', message: 'Tu carrito está vacío' },
      cart: { items: [], itemCount: 0, total: 0, currency: 'CLP' },
    });
    fixture.detectChanges();
    expect(element.textContent).toContain('Tu carrito está vacío');
    expect(element.querySelector('a.primary')?.getAttribute('href')).toBe('/catalogo');
  });

  it('descarta una consulta en curso al cerrar sesión', () => {
    const { fixture, element } = render();
    const request = http.expectOne(url);
    current.set(null);
    fixture.detectChanges();
    expect(request.cancelled).toBeTrue();
    expect(element.textContent).toContain('Inicia sesión para revisar tu compra');
  });
});
