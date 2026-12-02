import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AccountSummary, RegisterRequest } from './account.model';

export type PasswordTokenKind = 'activation' | 'reset';

interface MessageResponse { message: string; }

/** Rutas públicas de `api/auth`: no necesitan sesión iniciada. */
@Injectable({ providedIn: 'root' })
export class AccountAccessService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/auth`;

  register(request: RegisterRequest): Observable<AccountSummary> {
    return this.http.post<AccountSummary>(`${this.base}/register`, request).pipe(timeout(10000));
  }

  requestPasswordLink(email: string): Observable<string> {
    return this.http.post<MessageResponse>(`${this.base}/password/forgot`, { email })
      .pipe(timeout(10000), map(response => response.message));
  }

  setPassword(kind: PasswordTokenKind, token: string, password: string): Observable<string> {
    const path = kind === 'activation' ? 'activate' : 'password/reset';
    return this.http.post<MessageResponse>(`${this.base}/${path}`, { token, password })
      .pipe(timeout(10000), map(response => response.message));
  }
}
