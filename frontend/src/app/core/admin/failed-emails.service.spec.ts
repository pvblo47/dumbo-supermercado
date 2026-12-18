import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FailedEmail, FailedEmailsService } from './failed-emails.service';

describe('FailedEmailsService', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  it('lee los correos desde items', () => {
    const http = TestBed.inject(HttpTestingController);
    let items: FailedEmail[] = [];
    TestBed.inject(FailedEmailsService).list().subscribe(value => items = value);
    const request = http.expectOne('/api/admin/email-outbox/failed');
    expect(request.request.headers.has('Authorization')).toBeTrue();
    request.flush({ items: [{ id: '1', toEmail: 'a@b.cl', kind: 'PasswordReset' }] });
    expect(items.length).toBe(1);
  });

  it('reintenta con POST y devuelve el mensaje de la API', () => {
    const http = TestBed.inject(HttpTestingController);
    let message = '';
    TestBed.inject(FailedEmailsService).retry('xyz').subscribe(value => message = value);
    const request = http.expectOne('/api/admin/email-outbox/xyz/retry');
    expect(request.request.method).toBe('POST');
    request.flush({ message: 'El correo volverá a intentarse en unos segundos.' });
    expect(message).toContain('volverá');
  });
});
