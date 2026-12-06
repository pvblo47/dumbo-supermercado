import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RegisterPage } from './register-page';

describe('RegisterPage', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  const render = () => {
    const fixture = TestBed.createComponent(RegisterPage);
    fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, el: fixture.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController) };
  };

  const fill = (page: RegisterPage, password = 'Dumbo2026x') => page.form.setValue({
    firstName: ' Ana ', lastName: 'Soto', email: 'ana@dumbo.cl', phone: '+56912345678', password, confirm: password,
  });

  it('no envía el formulario con datos inválidos y explica qué falta', () => {
    const { fixture, el, http } = render();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(el.textContent).toContain('Los nombres son obligatorios');
    expect(el.textContent).toContain('El correo es obligatorio');
    http.expectNone('/api/auth/register');
  });

  it('avisa si las contraseñas no coinciden', () => {
    const { fixture, page, el } = render();
    fill(page);
    page.form.controls.confirm.setValue('Dumbo2026y');
    page.submit();
    fixture.detectChanges();
    expect(el.textContent).toContain('Las contraseñas no coinciden');
  });

  it('solo registra al aceptar la confirmación final y mantiene la contraseña fuera de la revisión', () => {
    const { fixture, page, el, http } = render();
    fill(page);
    page.submit();
    fixture.detectChanges();
    expect(el.textContent).toContain('Revisa tus datos');
    expect(el.textContent).not.toContain('Dumbo2026x');
    http.expectNone('/api/auth/register');
    (el.querySelector('.actions .primary') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelector('dialog')!.open).toBeTrue();
    http.expectNone('/api/auth/register');
    (el.querySelector('dialog .primary') as HTMLButtonElement).click();
    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({ firstName: 'Ana', lastName: 'Soto', email: 'ana@dumbo.cl', phone: '+56912345678', password: 'Dumbo2026x' });
    request.flush({ id: '1', email: 'ana@dumbo.cl', firstName: 'Ana', lastName: 'Soto', phone: '+56912345678', role: 'Client', status: 'Active' }, { status: 201, statusText: 'Created' });
    fixture.detectChanges();
    expect(el.textContent).toContain('¡Listo, Ana!');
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
  });
});
