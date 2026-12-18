import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SessionService } from '../../../core/auth/session.service';
import { RegisterPage } from './register-page';

const registered = {
  id: '1', email: 'ana@dumbo.cl', firstName: 'Ana', lastName: 'Soto', phone: '+56912345678',
  role: 'Client', status: 'Active',
};

describe('RegisterPage', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  afterEach(() => TestBed.inject(SessionService).signOut());

  const render = () => {
    const fixture = TestBed.createComponent(RegisterPage);
    fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, el: fixture.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController) };
  };

  const fill = (page: RegisterPage, password = 'Dumbo2026x') => page.form.setValue({
    firstName: ' Ana ', lastName: 'Soto', email: 'ana@dumbo.cl', phone: '+56912345678', password, confirm: password,
  });

  function type(el: HTMLElement, field: string, value: string) {
    const input = el.querySelector<HTMLInputElement>(`[data-field="${field}"] input`)!;
    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
    return input;
  }

  it('no envía el formulario con datos inválidos y explica qué falta', () => {
    const { fixture, el, http } = render();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(el.textContent).toContain('Los nombres son obligatorios');
    expect(el.textContent).toContain('El correo es obligatorio');
    http.expectNone('/api/auth/register');
  });

  it('muestra el error al escribir y lo borra al corregir antes de enviar', () => {
    const { fixture, page, el, http } = render();
    const email = type(el, 'email', 'correo-incompleto');
    type(el, 'firstName', '   ');
    type(el, 'phone', 'teléfono');
    fixture.detectChanges();

    expect(page.form.controls.email.touched).toBeFalse();
    expect(email.getAttribute('aria-invalid')).toBe('true');
    expect(el.querySelector('#email-error')?.textContent).toContain('formato válido');
    expect(el.querySelector('#firstName-error')).not.toBeNull();
    expect(el.querySelector('#phone-error')).not.toBeNull();
    expect(el.querySelector('#lastName-error')).toBeNull();

    type(el, 'email', 'ana@example.test');
    fixture.detectChanges();
    expect(el.querySelector('#email-error')).toBeNull();
    expect(email.getAttribute('aria-invalid')).toBe('false');
    http.expectNone('/api/auth/register');
  });

  it('avisa al escribir una contraseña débil o una confirmación que no coincide', () => {
    const { fixture, el, http } = render();
    type(el, 'password', 'abc');
    type(el, 'confirm', 'distinta');
    fixture.detectChanges();
    expect(el.querySelector('#password-error')?.textContent).toContain('estándares de seguridad');
    expect(el.querySelector('#confirm-error')?.textContent).toContain('Las contraseñas no coinciden');
    http.expectNone('/api/auth/register');
  });

  it('oculta la contraseña por defecto y conserva las reglas al volver a editar', () => {
    const { fixture, page, el } = render();
    fill(page);
    fixture.detectChanges();
    const password = el.querySelector<HTMLInputElement>('[data-field=password] input')!;
    const visibility = el.querySelector<HTMLButtonElement>('[data-field=password] .toggle')!;
    expect(password.type).toBe('password');
    visibility.click();
    fixture.detectChanges();
    expect(password.type).toBe('text');
    visibility.click();
    fixture.detectChanges();
    expect(password.type).toBe('password');

    page.submit();
    fixture.detectChanges();
    (el.querySelector('.actions .ghost') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelectorAll('.rules li.ok').length).toBe(4);
    expect(el.querySelector<HTMLInputElement>('[data-field=password] input')?.type).toBe('password');
  });

  it('inicia sesión después de confirmar el alta y mantiene la contraseña fuera de la revisión', () => {
    const { fixture, page, el, http } = render();
    fill(page);
    page.submit();
    fixture.detectChanges();
    expect(el.textContent).toContain('Revisa tus datos');
    expect(el.textContent).not.toContain('Dumbo2026x');
    http.expectNone('/api/auth/register');
    http.expectNone('/api/auth/login');
    (el.querySelector('.actions .primary') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('dialog')!.open).toBeTrue();
    http.expectNone('/api/auth/register');
    http.expectNone('/api/auth/login');
    (el.querySelector('dialog .primary') as HTMLButtonElement).click();
    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({ firstName: 'Ana', lastName: 'Soto', email: 'ana@dumbo.cl', phone: '+56912345678', password: 'Dumbo2026x' });
    http.expectNone('/api/auth/login');
    request.flush(registered, { status: 201, statusText: 'Created' });
    const login = http.expectOne({ url: '/api/auth/login', method: 'POST' });
    expect(login.request.body).toEqual({ email: 'ana@dumbo.cl', password: 'Dumbo2026x' });
    login.flush({
      accessToken: 'jwt-de-prueba', tokenType: 'Bearer',
      expiresAt: new Date(Date.now() + 60_000).toISOString(), account: registered,
    });
    fixture.detectChanges();
    expect(el.textContent).toContain('¡Listo, Ana!');
    expect(el.textContent).toContain('Ya iniciaste sesión');
    expect(el.querySelector('.done a.primary')?.getAttribute('href')).toBe('/catalogo');
    expect(TestBed.inject(SessionService).current()?.account.id).toBe(registered.id);
  });

  it('conserva el alta y ofrece el inicio manual si falla la sesión automática', () => {
    const { fixture, page, el, http } = render();
    fill(page);
    page.submit();
    fixture.detectChanges();
    (el.querySelector('.actions .primary') as HTMLButtonElement).click();
    (el.querySelector('dialog .primary') as HTMLButtonElement).click();
    http.expectOne('/api/auth/register').flush(registered, { status: 201, statusText: 'Created' });
    http.expectOne('/api/auth/login').flush(null, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    expect(el.textContent).toContain('Tu cuenta quedó creada');
    expect(el.querySelector('.done a.primary')?.getAttribute('href')).toBe('/login');
    expect(TestBed.inject(SessionService).current()).toBeNull();
    http.expectNone('/api/auth/register');
  });

  it('permite cancelar en ambas etapas sin registrar ni perder los datos', () => {
    const { fixture, page, el, http } = render();
    fill(page);
    page.submit();
    fixture.detectChanges();
    (el.querySelector('.actions .primary') as HTMLButtonElement).click();
    fixture.detectChanges();
    (el.querySelector('dialog .ghost') as HTMLButtonElement).click();
    expect(el.querySelector('dialog')!.open).toBeFalse();
    http.expectNone('/api/auth/register');
    (el.querySelector('.actions .ghost') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('form')).not.toBeNull();
    expect(page.form.value.email).toBe('ana@dumbo.cl');
    http.expectNone('/api/auth/register');
    http.expectNone('/api/auth/login');
  });

  it('ofrece recuperar la contraseña si el correo ya está registrado', () => {
    const { fixture, page, el, http } = render();
    fill(page);
    page.submit();
    fixture.detectChanges();
    (el.querySelector('.actions .primary') as HTMLButtonElement).click();
    (el.querySelector('dialog .primary') as HTMLButtonElement).click();
    http.expectOne('/api/auth/register').flush(
      { title: 'El correo ya está registrado', status: 409, code: 'EMAIL_ALREADY_REGISTERED', errors: { email: ['El correo ya está registrado'] } },
      { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    expect(el.querySelector('.alert')!.textContent).toContain('recupera tu contraseña');
    expect(el.querySelector('#email-error')!.textContent).toContain('El correo ya está registrado');
    page.submit();
    fixture.detectChanges();
    expect(el.querySelector('form')).not.toBeNull();
    http.expectNone('/api/auth/register');

    type(el, 'email', 'otro@example.test');
    fixture.detectChanges();
    expect(el.querySelector('.alert')).toBeNull();
    expect(el.querySelector('#email-error')).toBeNull();
    page.submit();
    fixture.detectChanges();
    expect(el.textContent).toContain('Revisa tus datos');
  });
});
