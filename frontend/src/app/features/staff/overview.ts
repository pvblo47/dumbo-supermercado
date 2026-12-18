import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, Subject, switchMap } from 'rxjs';
import { ProductService } from '../../core/api/product.service';
import { SessionService } from '../../core/auth/session.service';
import { ManagedAccountsService, ManagedKind } from '../../core/staff/managed-accounts.service';
import { StaffRequest } from '../../core/staff/staff-request';
import { DumboLoader } from '../../shared/dumbo-loader/dumbo-loader';
import { LINKS } from '../../shared/staff-menu/staff-menu';

@Component({
  imports: [RouterLink, DumboLoader],
  templateUrl: './overview.html',
  styleUrl: './overview.scss',
})
export class Overview {
  private readonly accounts = inject(ManagedAccountsService);
  private readonly catalog = inject(ProductService);
  private readonly request = inject(StaffRequest);
  protected readonly user = inject(SessionService).current()?.account;
  protected readonly actions = LINKS.filter(l => l.path !== '/gestion' && l.roles.includes(this.user?.role ?? 'Client'));
  protected readonly refresh = new Subject<void>();
  private readonly reload = this.refresh.pipe(startWith(undefined));
  private count(kind: ManagedKind) {
    return toSignal(this.reload.pipe(switchMap(() =>
      this.accounts.list(kind, {page:1, pageSize:1, deleted:false, status:null, search:''}).pipe(
        map(page => page.total), catchError(error => { this.request.handleUnauthorized(error); return of(null); }),
        startWith(undefined)))));
  }
  protected readonly clients = this.count('clients');
  protected readonly workers = this.user?.role === 'Admin' ? this.count('workers') : null;
  protected readonly products = toSignal(this.reload.pipe(switchMap(() => this.catalog.getProducts().pipe(
    catchError(() => of(null)), startWith(undefined)))));
  protected readonly stockAlerts = toSignal(this.reload.pipe(
    switchMap(() => this.catalog.getStockAlerts().pipe(
      catchError(error => {
        this.request.handleUnauthorized(error);
        return of(null);
      }),
      startWith(undefined)
    ))
  ));
  protected readonly metrics = computed(() => [
    { label:'Clientes vigentes', value:this.clients(), path:'M15 20v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2 M12 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0 M16 4a3.5 3.5 0 0 1 0 7 M18 14q4 1 4 6' },
    ...(this.workers ? [{label:'Trabajadores vigentes',value:this.workers(),path:'M2 6h20v14H2z M9 3h6v5H9z M10 12a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M5 17q3-4 6 0 M15 12h4 M15 16h3'}] : []),
    {label:'Productos',value:this.products() === null ? null : this.products()?.length,path:'M3 7l9-5 9 5v10l-9 5-9-5z M3 7l9 5 9-5 M12 12v10 M7 5l9 5'},
    {label:'Sin stock',value:this.products() === null ? null : this.products()?.filter(p => p.stock === 0).length,path:'M12 3 2 21h20z M12 10v4 M12 17v.3'},
  ]);
  protected readonly categories = computed(() => {
    const totals = new Map<string,number>();
    for (const item of this.products() ?? []) totals.set(item.category,(totals.get(item.category) ?? 0)+1);
    return Array.from(totals, ([name,count]) => ({name,count})).sort((a,b)=>b.count-a.count);
  });
}
