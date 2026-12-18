import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AccountAccessService } from './account-access.service';
import { toApiProblem } from './api-problem';

describe('AccountAccessService', () => {
  let service: AccountAccessService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(AccountAccessService);
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  it('envía la activación y el restablecimiento a sus rutas', () => {
    service.setPassword('activation', 'abc', 'Dumbo2026x').subscribe();
    const activate = http.expectOne('/api/auth/activate');
    expect(activate.request.body).toEqual({ token: 'abc', password: 'Dumbo2026x' });
    activate.flush({ message: 'ok' });

    service.setPassword('reset', 'xyz', 'Dumbo2026x').subscribe();
    http.expectOne('/api/auth/password/reset').flush({ message: 'ok' });
  });

  it('traduce un 409 de registro con su código y errores por campo', () => {
    let result: ReturnType<typeof toApiProblem> | undefined;
    service.register({ email: 'ana@dumbo.cl', firstName: 'Ana', lastName: 'Soto', phone: '+56912345678', password: 'Dumbo2026x' })
      .subscribe({ error: e => result = toApiProblem(e) });
    http.expectOne('/api/auth/register').flush(
      { title: 'El correo ya está registrado', code: 'EMAIL_ALREADY_REGISTERED', errors: { email: ['El correo ya está registrado'] } },
      { status: 409, statusText: 'Conflict' });

    expect(result!.code).toBe('EMAIL_ALREADY_REGISTERED');
    expect(result!.fieldErrors.email).toEqual(['El correo ya está registrado']);
  });

  it('muestra un mensaje de conexión si el servidor no responde', () => {
    let message = '';
    service.requestPasswordLink('ana@dumbo.cl').subscribe({ error: e => message = toApiProblem(e).message });
    http.expectOne('/api/auth/password/forgot').error(new ProgressEvent('error'), { status: 0 });
    expect(message).toContain('No pudimos conectar');
  });
});
