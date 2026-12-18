import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { isOpenIncident, PaymentIncidentsService } from './payment-incidents.service';

describe('PaymentIncidentsService', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  it('lista las incidencias con el token de la sesión', () => {
    const http = TestBed.inject(HttpTestingController);
    TestBed.inject(PaymentIncidentsService).list().subscribe();
    const request = http.expectOne('/api/admin/payments/incidents');
    expect(request.request.method).toBe('GET');
    expect(request.request.headers.has('Authorization')).toBeTrue();
  });

  it('pide la revisión con POST y entrega el nuevo estado', () => {
    const http = TestBed.inject(HttpTestingController);
    let status = '';
    TestBed.inject(PaymentIncidentsService).review('abc').subscribe(value => status = value);
    const request = http.expectOne('/api/admin/payments/incidents/abc/review');
    expect(request.request.method).toBe('POST');
    request.flush({ orderId: 'abc', status: 'Paid' });
    expect(status).toBe('Paid');
  });

  it('distingue los estados que siguen abiertos', () => {
    expect(isOpenIncident('StockIncident')).toBeTrue();
    expect(isOpenIncident('Paid')).toBeFalse();
  });
});
