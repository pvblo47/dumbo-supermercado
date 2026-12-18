import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ManagedAccountsService } from './managed-accounts.service';

describe('ManagedAccountsService', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  it('arma el listado con búsqueda, estado y página', () => {
    const http = TestBed.inject(HttpTestingController);
    TestBed.inject(ManagedAccountsService)
      .list('clients', { search: ' soto ', status: 'Active', page: 2, pageSize: 20, deleted: false }).subscribe();
    const request = http.expectOne(r => r.url === '/api/clients');
    expect(request.request.params.get('search')).toBe('soto');
    expect(request.request.params.get('status')).toBe('Active');
    expect(request.request.params.get('page')).toBe('2');
    expect(request.request.headers.has('Authorization')).toBeTrue();
  });

  it('usa la vista de eliminados sin filtro de estado', () => {
    const http = TestBed.inject(HttpTestingController);
    TestBed.inject(ManagedAccountsService)
      .list('workers', { search: '', status: 'Active', page: 1, pageSize: 20, deleted: true }).subscribe();
    const request = http.expectOne(r => r.url === '/api/workers/deleted');
    expect(request.request.params.has('status')).toBeFalse();
    expect(request.request.params.has('search')).toBeFalse();
  });

  it('elimina con DELETE y el resto de las acciones con POST', () => {
    const http = TestBed.inject(HttpTestingController);
    const service = TestBed.inject(ManagedAccountsService);
    service.apply('clients', 'abc', 'delete').subscribe();
    service.apply('clients', 'abc', 'disable').subscribe();
    expect(http.expectOne('/api/clients/abc').request.method).toBe('DELETE');
    expect(http.expectOne('/api/clients/abc/disable').request.method).toBe('POST');
  });
});
