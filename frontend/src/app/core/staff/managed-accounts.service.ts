import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AccountStatus, AccountSummary } from '../auth/account.model';
import { StaffRequest } from './staff-request';

export type ManagedKind = 'clients' | 'workers';
export type ListedStatus = Exclude<AccountStatus, 'Deleted'>;
export type AccountAction = 'disable' | 'enable' | 'delete' | 'restore';

export interface AccountInput {
  email: string;
  firstName: string;
  lastName: string;
  phone: string;
}

export interface AccountPage {
  items: AccountSummary[];
  total: number;
  page: number;
  pageSize: number;
}

export interface AccountQuery {
  search: string;
  status: ListedStatus | null;
  page: number;
  pageSize: number;
  deleted: boolean;
}

@Injectable({ providedIn: 'root' })
export class ManagedAccountsService {
  private readonly http = inject(HttpClient);
  private readonly request = inject(StaffRequest);

  list(kind: ManagedKind, query: AccountQuery): Observable<AccountPage> {
    let params = new HttpParams().set('page', query.page).set('pageSize', query.pageSize);
    if (query.search.trim()) params = params.set('search', query.search.trim());
    if (query.status && !query.deleted) params = params.set('status', query.status);
    const path = query.deleted ? `${this.base(kind)}/deleted` : this.base(kind);
    return this.http.get<AccountPage>(path, { ...this.request.options(), params }).pipe(timeout(10000));
  }

  create(kind: ManagedKind, input: AccountInput): Observable<AccountSummary> {
    return this.http.post<AccountSummary>(this.base(kind), input, this.request.options()).pipe(timeout(10000));
  }

  update(kind: ManagedKind, id: string, input: AccountInput): Observable<AccountSummary> {
    return this.http.put<AccountSummary>(this.item(kind, id), input, this.request.options()).pipe(timeout(10000));
  }

  apply(kind: ManagedKind, id: string, action: AccountAction): Observable<AccountSummary> {
    const options = this.request.options();
    const request = action === 'delete'
      ? this.http.delete<AccountSummary>(this.item(kind, id), options)
      : this.http.post<AccountSummary>(`${this.item(kind, id)}/${action}`, null, options);
    return request.pipe(timeout(10000));
  }

  resendActivation(kind: ManagedKind, id: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(`${this.item(kind, id)}/activation-link`, null, this.request.options())
      .pipe(timeout(10000));
  }

  private base(kind: ManagedKind) {
    return `${environment.apiBaseUrl}/${kind}`;
  }

  private item(kind: ManagedKind, id: string) {
    return `${this.base(kind)}/${encodeURIComponent(id)}`;
  }
}
