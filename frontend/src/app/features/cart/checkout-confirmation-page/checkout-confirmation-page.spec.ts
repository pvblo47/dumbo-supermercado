import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { fakeAsync, TestBed, tick } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LoginResponse } from '../../../core/auth/account.model';
import { SessionService } from '../../../core/auth/session.service';
import { CartService } from '../../../core/cart/cart.service';
import { CheckoutOrder, CheckoutReviewService } from '../../../core/cart/checkout-review.service';
import { CheckoutConfirmationPage } from './checkout-confirmation-page';

describe('CheckoutConfirmationPage', () => {
  const orderId = '6063a986-d217-4dfc-8028-25027465d999';
  const url = `/api/checkout/orders/${orderId}`;
  const order: CheckoutOrder = {
    orderId, status: 'AwaitingPayment', total: 7470, currency: 'CLP', reservedUntil: '2027-01-01T10:15:00Z',
    paidAt: null, authorizationCode: null, serverTime: '2027-01-01T10:04:58Z',
    webpayPaymentUntil: '2027-01-01T10:10:00Z', webpayResumeUntil: '2027-01-01T10:05:00Z', canCancel: true,
    lines: [{ sku: 'PAN', name: 'Pan integral', quantity: 3, unitPrice: 2490, lineTotal: 7470 }],
  };

  function render(exited = false) {
    const account: LoginResponse = {
      accessToken: 'demo-token', tokenType: 'Bearer', expiresAt: '2030-01-01T00:00:00Z',
      account: { id: '1', email: 'demo@example.test', firstName: 'Demo', lastName: 'Dumbo',
        phone: '+56912345678', role: 'Client', status: 'Active' },
    };
    const refresh = jasmine.createSpy('refresh');
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: {
          paramMap: of(convertToParamMap({ orderId })),
          queryParamMap: of(convertToParamMap(exited ? { salida: 'webpay' } : {})),
        } },
        { provide: SessionService, useValue: { current: signal(account), restoring: signal(false) } },
        { provide: CartService, useValue: { refresh } }],
    });
    const fixture = TestBed.createComponent(CheckoutConfirmationPage);

    fixture.detectChanges();
    tick();
    return { fixture, element: fixture.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController), refresh };
  }

  it('explains the exit from Webpay and shows the receipt only after bank approval', fakeAsync(() => {
    const { fixture, element, http, refresh } = render(true);
    const pending = http.expectOne(url);
    expect(pending.request.headers.get('Authorization')).toBe('Bearer demo-token');
    pending.flush({ ...order, status: 'PendingVerification', webpayResumeUntil: null });
    fixture.detectChanges();
    expect(element.querySelector('h1')?.textContent).toBe('Estado del pago');
    expect(element.textContent).toContain('Saliste de Webpay');
    expect(element.textContent).toContain('Tus productos siguen en el carrito');
    expect(element.querySelector('a.primary')?.getAttribute('href')).toBe('/carrito');
    expect(element.textContent).not.toContain('Total pagado');
    expect(refresh).not.toHaveBeenCalled();

    tick(10000);
    http.expectOne(url).flush({ ...order, status: 'Paid', paidAt: '2027-01-01T10:10:00Z', authorizationCode: 'TEST01' });
    fixture.detectChanges();
    expect(element.querySelector('h1')?.textContent).toBe('Confirmación');
    expect(element.textContent).toContain('Compra confirmada');
    expect(element.textContent).toContain('Total pagado');
    expect(element.textContent).toContain('$7.470 CLP');
    expect(element.textContent).toContain('Pan integral');
    expect(refresh).toHaveBeenCalledTimes(1);
    tick(10000);
    fixture.destroy();
    http.verify();
  }));

  it('counts down and opens the initial Webpay link before it expires', fakeAsync(() => {
    const { fixture, element, http } = render();
    const submit = spyOn(TestBed.inject(CheckoutReviewService), 'submitPayment');
    http.expectOne(url).flush(order);
    fixture.detectChanges();
    expect(element.querySelector('[role=timer]')?.textContent?.trim()).toBe('05:02');

    element.querySelector<HTMLButtonElement>('button.primary')!.click();
    const reopen = http.expectOne({ method: 'POST', url: `${url}/webpay` });
    const payment = { token: 'sandbox-existing-attempt', url: 'https://webpay3gint.transbank.cl/webpayserver/initTransaction' };
    reopen.flush(payment);
    expect(submit).toHaveBeenCalledOnceWith(payment, orderId);
    http.expectNone({ method: 'POST', url: '/api/checkout/orders' });
    fixture.detectChanges();
    tick();
    http.expectOne(url).flush(order);

    tick(1000);
    fixture.detectChanges();
    expect(element.querySelector('[role=timer]')?.textContent?.trim()).toBe('05:01');
    tick(1000);
    fixture.detectChanges();
    expect(element.querySelector('[role=timer]')?.textContent?.trim()).toBe('05:00');
    expect(element.textContent).not.toContain('Continuar en Webpay');
    expect(element.textContent).toContain('Cancelar operación');
    fixture.destroy();
    http.verify();
  }));

  it('does not send the link again after returning to Dumbo and submits the cancellation request', fakeAsync(() => {
    const storageKey = 'dumbo.webpay.openedOrder';
    sessionStorage.setItem(storageKey, orderId);
    const { fixture, element, http } = render();
    sessionStorage.removeItem(storageKey);
    http.expectOne(url).flush(order);
    fixture.detectChanges();
    expect(element.textContent).not.toContain('Continuar en Webpay');

    element.querySelector<HTMLButtonElement>('.cancel-action')!.click();
    const dialog = element.querySelector<HTMLDialogElement>('dialog')!;
    dialog.querySelector<HTMLButtonElement>('button.primary')!.click();
    const requested = { ...order, status: 'CancellationRequested', canCancel: false };
    http.expectOne({ method: 'POST', url: `${url}/cancel` }).flush(requested);
    fixture.detectChanges();
    expect(element.textContent).toContain('Cancelación solicitada');
    http.expectNone({ method: 'POST', url: `${url}/webpay` });
    expect(dialog.open).toBeFalse();
    fixture.destroy();
    http.verify();
  }));

  it('requires confirmation and lets the customer recheck a pending cancellation', fakeAsync(() => {
    const { fixture, element, http, refresh } = render();
    http.expectOne(url).flush({ ...order, serverTime: '2027-01-01T10:09:59Z' });
    tick(1000);
    fixture.detectChanges();
    expect(element.textContent).toContain('Terminó el tiempo estimado');
    expect(element.textContent).not.toContain('Operación cancelada');

    const cancel = element.querySelector<HTMLButtonElement>('.cancel-action')!;
    const dialog = element.querySelector<HTMLDialogElement>('dialog')!;
    cancel.click();
    expect(dialog.open).toBeTrue();
    dialog.querySelector<HTMLButtonElement>('button.secondary')!.click();
    expect(dialog.open).toBeFalse();
    http.expectNone(`${url}/cancel`);

    cancel.click();
    dialog.querySelector<HTMLButtonElement>('button.primary')!.click();
    const requested = { ...order, status: 'CancellationRequested', webpayResumeUntil: null, canCancel: false };
    http.expectOne({ method: 'POST', url: `${url}/cancel` }).flush(requested);
    fixture.detectChanges();
    expect(element.textContent).toContain('Cancelación solicitada');
    expect(element.textContent).not.toContain('Continuar en Webpay');
    expect(refresh).not.toHaveBeenCalled();

    tick();
    http.expectOne(url).flush(requested);
    fixture.detectChanges();
    element.querySelector<HTMLButtonElement>('.status-links button')!.click();
    http.expectOne({ method: 'POST', url: `${url}/cancel` }).flush({ ...requested, status: 'Cancelled' });
    fixture.detectChanges();
    expect(element.textContent).toContain('Operación cancelada');
    expect(element.querySelector('a.primary')?.getAttribute('href')).toBe('/carrito');
    expect(refresh).toHaveBeenCalledTimes(1);
    fixture.destroy();
    http.verify();
  }));
});
