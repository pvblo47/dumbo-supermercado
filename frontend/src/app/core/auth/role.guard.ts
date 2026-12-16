import { inject } from '@angular/core';
import { toObservable } from '@angular/core/rxjs-interop';
import { CanActivateFn, Router } from '@angular/router';
import { filter, map, take } from 'rxjs';
import { AccountRole } from './account.model';
import { SessionService } from './session.service';

export function roleGuard(...roles: AccountRole[]): CanActivateFn {
  return (_route, state) => {
    const session = inject(SessionService);
    const router = inject(Router);
    return toObservable(session.restoring).pipe(
      filter(restoring => !restoring),
      take(1),
      map(() => {
        const account = session.current()?.account;
        if (!account) return router.createUrlTree(['/login'], { queryParams: { volver: state.url } });
        return roles.includes(account.role) ? true : router.createUrlTree(['/']);
      }),
    );
  };
}
