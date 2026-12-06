import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { SetPasswordPage } from './set-password-page';

describe('SetPasswordPage', () => {
  const setup = (kind: 'activation' | 'reset', token: string | null) => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { data: { kind }, queryParamMap: convertToParamMap(token ? { token } : {}) } } },
      ],
    });
    const fixture = TestBed.createComponent(SetPasswordPage);
    fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, el: fixture.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController) };
  };

  it('pide un enlace nuevo si falta el token', () => {
    const { el } = setup('reset', null);
    expect(el.textContent).toContain('El enlace está incompleto');
  });

  it('activa la cuenta con el token del correo', () => {
    const { fixture, page, el, http } = setup('activation', 'tok-1');
    expect(el.querySelector('h1')!.textContent).toContain('Elige tu contraseña');
    page.form.setValue({ password: 'Dumbo2026x', confirm: 'Dumbo2026x' });
    page.submit();
    const request = http.expectOne('/api/auth/activate');
    expect(request.request.body).toEqual({ token: 'tok-1', password: 'Dumbo2026x' });
    request.flush({ message: 'ok' });
    fixture.detectChanges();
    expect(el.textContent).toContain('¡Cuenta activada!');
  });

  it('explica que el enlace venció', () => {
    const { fixture, page, el, http } = setup('reset', 'viejo');
    page.form.setValue({ password: 'Dumbo2026x', confirm: 'Dumbo2026x' });
    page.submit();
    http.expectOne('/api/auth/password/reset').flush(
      { title: 'El enlace no es válido o ya venció', status: 400, code: 'INVALID_OR_EXPIRED_TOKEN' },
      { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();
    expect(el.textContent).toContain('Pedir un enlace nuevo');
  });

  it('no envía una contraseña débil', () => {
    const { fixture, page, el, http } = setup('reset', 'tok');
    page.form.setValue({ password: 'debil', confirm: 'debil' });
    page.submit();
    fixture.detectChanges();
    expect(el.textContent).toContain('no cumple los estándares de seguridad');
    http.expectNone('/api/auth/password/reset');
  });
});
