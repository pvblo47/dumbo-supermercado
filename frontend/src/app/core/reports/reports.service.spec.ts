import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ReportsService } from './reports.service';

describe('ReportsService', () => {
  let service: ReportsService;
  let http: HttpTestingController;
  const empty = { corte: null, filasInvalidasDelCorte: 0, sinDatos: true, mensaje: 'Sin datos para el período seleccionado', datos: null };

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    service = TestBed.inject(ReportsService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('envía fechas y categoría a las ventas, y solo la categoría al stock', () => {
    let result: unknown;
    service.load({ from: '2026-12-01', to: '2026-12-12', category: 'Lácteos' }).subscribe(r => (result = r));

    for (const path of ['summary', 'products', 'categories']) {
      const req = http.expectOne(r => r.url === `/api/admin/reports/${path}`);
      expect(req.request.params.get('from')).toBe('2026-12-01');
      expect(req.request.params.get('to')).toBe('2026-12-12');
      expect(req.request.params.get('category')).toBe('Lácteos');
      req.flush(empty);
    }
    const stock = http.expectOne(r => r.url === '/api/admin/reports/stock-by-category');
    expect(stock.request.params.has('from')).toBeFalse();
    expect(stock.request.params.has('to')).toBeFalse();
    expect(stock.request.params.get('category')).toBe('Lácteos');
    stock.flush(empty);

    expect(result).toEqual({ summary: empty, products: empty, categories: empty, stock: empty });
  });

  it('consulta todo el histórico cuando no hay fechas', () => {
    service.load({ from: null, to: null, category: null }).subscribe();
    const requests = http.match(r => r.url.startsWith('/api/admin/reports/'));
    expect(requests.length).toBe(4);
    for (const req of requests) {
      expect(req.request.params.keys()).toEqual([]);
      req.flush(empty);
    }
  });
});
