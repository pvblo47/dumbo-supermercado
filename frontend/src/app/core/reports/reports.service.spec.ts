import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CutoffMismatchError, ReportsService } from './reports.service';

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

  it('reintenta una vez si los cuatro endpoints devuelven cortes distintos', () => {
    const old = { ...empty, corte: '2026-12-16T06:00:00-03:00', sinDatos: false };
    const current = { ...old, corte: '2026-12-17T06:00:00-03:00' };
    let result: unknown;
    service.load({ from: null, to: null, category: null }).subscribe(r => (result = r));
    const first = http.match(r => r.url.startsWith('/api/admin/reports/'));
    first.forEach((req, i) => req.flush(i === 0 ? old : current));
    const second = http.match(r => r.url.startsWith('/api/admin/reports/'));
    expect(second.length).toBe(4);
    second.forEach(req => req.flush(current));
    expect(result).toEqual({ summary: current, products: current, categories: current, stock: current });
  });

  it('falla si el corte sigue siendo distinto tras el reintento', () => {
    const old = { ...empty, corte: '2026-12-16T06:00:00-03:00', sinDatos: false };
    const current = { ...old, corte: '2026-12-17T06:00:00-03:00' };
    let failure: unknown;
    service.load({ from: null, to: null, category: null }).subscribe({ error: e => (failure = e) });
    for (let attempt = 0; attempt < 2; attempt++) {
      http.match(r => r.url.startsWith('/api/admin/reports/')).forEach((req, i) => req.flush(i === 0 ? old : current));
    }
    expect(failure instanceof CutoffMismatchError).toBeTrue();
  });
});
