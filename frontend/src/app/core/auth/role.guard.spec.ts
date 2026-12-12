import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, RouterStateSnapshot, UrlTree } from '@angular/router';
import { firstValueFrom, isObservable, Observable } from 'rxjs';
import { AccountRole } from './account.model';
import { roleGuard } from './role.guard';
import { SessionService } from './session.service';

describe('roleGuard', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  }));

  afterEach(() => TestBed.inject(SessionService).signOut());

  const run = (...roles: AccountRole[]) => TestBed.runInInjectionContext(() => {
    const result = roleGuard(...roles)({} as ActivatedRouteSnapshot, { url: '/gestion/clientes' } as RouterStateSnapshot);
    return firstValueFrom(result as Observable<boolean | UrlTree>);
  });

  const signIn = (role: AccountRole) => {
    const session = TestBed.inject(SessionService);
    session.login('a@dumbo.cl', 'x').subscribe();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/login').flush({
      accessToken: 't', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 60_000).toISOString(),
      account: { id: '1', email: 'a@dumbo.cl', firstName: 'A', lastName: 'B', phone: '1', role, status: 'Active' },
    });
  };

  it('manda al login con la ruta de vuelta si no hay sesión', async () => {
    TestBed.inject(SessionService).signOut();
    const result = await run('Worker', 'Admin');
    expect(result instanceof UrlTree && result.toString()).toBe('/login?volver=%2Fgestion%2Fclientes');
  });

  it('deja pasar al rol permitido y saca a los demás', async () => {
    signIn('Worker');
    expect(await run('Worker', 'Admin')).toBeTrue();
    const denied = await run('Admin');
    expect(denied instanceof UrlTree && denied.toString()).toBe('/');
  });
});
