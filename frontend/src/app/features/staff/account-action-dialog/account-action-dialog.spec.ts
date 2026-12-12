import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AccountSummary } from '../../../core/auth/account.model';
import { AccountActionDialog } from './account-action-dialog';

const account: AccountSummary = {
  id: 'abc', email: 'ana@dumbo.cl', firstName: 'Ana', lastName: 'Soto', phone: '+56912345678',
  role: 'Client', status: 'Active',
};

describe('AccountActionDialog', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  const render = () => {
    const fixture = TestBed.createComponent(AccountActionDialog);
    fixture.componentRef.setInput('kind', 'clients');
    fixture.detectChanges();
    fixture.componentInstance.open(account, 'disable');
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const click = (text: string) => {
      const button = [...el.querySelectorAll('button')].find(b => b.textContent?.includes(text))!;
      button.click();
      fixture.detectChanges();
    };
    return { fixture, el, click, http: TestBed.inject(HttpTestingController) };
  };

  it('pide confirmar datos y luego la confirmación final antes de llamar a la API', () => {
    const { el, click, http } = render();
    expect(el.textContent).toContain('Qué va a pasar');
    expect(el.textContent).not.toContain('¿Está seguro');
    click('Confirmar datos');
    expect(el.textContent).toContain('¿Está seguro que desea deshabilitar la cuenta de Ana Soto?');
    http.expectNone('/api/clients/abc/disable');
    click('Sí, deshabilitar');
    http.expectOne('/api/clients/abc/disable').flush({ ...account, status: 'Disabled' });
  });

  it('cancelar en la confirmación final no llama a la API', () => {
    const { el, click, http } = render();
    click('Confirmar datos');
    click('Cancelar');
    expect(el.textContent).not.toContain('¿Está seguro');
    click('Cancelar');
    http.expectNone(() => true);
  });
});
