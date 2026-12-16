import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { SessionService } from '../../core/auth/session.service';
import { Profile } from './profile';

describe('Mi cuenta', () => {
  function setup() {
    const signOut = jasmine.createSpy();
    const session = { signOut, restoring: () => false, current: () => ({
      accessToken: 'test', account: { role: 'Client', email: 'cliente@example.com' },
    }) };
    TestBed.configureTestingModule({
      imports: [Profile],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: SessionService, useValue: session }],
    });
    const fixture = TestBed.createComponent(Profile);
    fixture.detectChanges();
    const click = (label: string) => {
      const buttons = Array.from<HTMLButtonElement>(fixture.nativeElement.querySelectorAll('button'));
      buttons.find(b => b.textContent?.trim() === label)!.click();
      fixture.detectChanges();
    };
    return { signOut, click, fixture, http: TestBed.inject(HttpTestingController) };
  }

  it('permite cancelar ambas etapas sin escribir', () => {
    const { click, http, signOut } = setup();
    click('Eliminar mi cuenta');
    click('Cancelar');
    click('Eliminar mi cuenta');
    click('Continuar');
    click('Cancelar');
    http.verify();
    expect(signOut).not.toHaveBeenCalled();
  });

  for (const blocked of [true, false]) {
    it(blocked ? 'mantiene la sesión con compra pendiente' : 'cierra la sesión tras el 204', () => {
      const { click, fixture, http, signOut } = setup();
      click('Eliminar mi cuenta');
      click('Continuar');
      click('Sí, eliminar mi cuenta');
      const req = http.expectOne(r => r.method === 'DELETE' && r.url.endsWith('/auth/me'));
      expect(req.request.headers.get('Authorization')).toBe('Bearer test');
      if (blocked) req.flush({ code: 'PURCHASE_IN_PROGRESS' }, { status: 409, statusText: 'Conflict' });
      else req.flush(null, { status: 204, statusText: 'No Content' });
      fixture.detectChanges();
      expect(signOut.calls.count()).toBe(blocked ? 0 : 1);
      expect(fixture.nativeElement.textContent).toContain(blocked ? 'compra pendiente' : 'Cuenta eliminada');
      http.verify();
    });
  }
});
