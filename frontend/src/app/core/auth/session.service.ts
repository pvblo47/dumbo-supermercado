import { HttpClient, HttpHeaders } from '@angular/common/http';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { catchError, map, of, tap, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AccountSummary, LoginResponse } from './account.model';

const SESSION_KEY = 'dumbo.session';
const AUTH_URL = `${environment.apiBaseUrl}/auth`;

interface Credentials {
  accessToken: string;
  expiresAt: string;
}

function readCredentials(): Credentials | null {
  try {
    const value = JSON.parse(sessionStorage.getItem(SESSION_KEY) ?? 'null');
    return value && typeof value.accessToken === 'string' && value.accessToken
      && typeof value.expiresAt === 'string' && Date.parse(value.expiresAt) > Date.now()
      ? value : null;
  } catch {
    return null;
  }
}

@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly http = inject(HttpClient);
  private readonly state = signal<LoginResponse | null>(null);
  private readonly checking = signal(true);
  private expiry?: ReturnType<typeof setTimeout>;

  readonly current = this.state.asReadonly();
  readonly restoring = this.checking.asReadonly();

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.expiry));
    const credentials = readCredentials();
    if (!credentials) {
      this.signOut();
      return;
    }

    const headers = new HttpHeaders({ Authorization: `Bearer ${credentials.accessToken}` });
    this.http.get<AccountSummary>(`${AUTH_URL}/me`, { headers }).pipe(
      timeout(10000),
      catchError(() => of(null)),
    ).subscribe(account => {
      if (!this.checking()) return;
      if (account) {
        this.save({ ...credentials, tokenType: 'Bearer', account });
      } else {
        this.signOut();
      }
    });
  }

  login(email: string, password: string) {
    return this.http.post<LoginResponse>(`${AUTH_URL}/login`, { email, password }).pipe(
      timeout(10000),
      tap(session => this.save(session)),
      map(session => session.account),
    );
  }

  signOut() {
    clearTimeout(this.expiry);
    this.state.set(null);
    this.checking.set(false);
    try { sessionStorage.removeItem(SESSION_KEY); } catch { /* La sesión sigue siendo utilizable en memoria. */ }
  }

  private save(session: LoginResponse) {
    const remaining = Date.parse(session.expiresAt) - Date.now();
    if (!Number.isFinite(remaining) || remaining <= 0) {
      this.signOut();
      return;
    }

    clearTimeout(this.expiry);
    this.state.set(session);
    this.checking.set(false);
    this.expiry = setTimeout(() => this.signOut(), remaining);
    try {
      sessionStorage.setItem(SESSION_KEY, JSON.stringify({
        accessToken: session.accessToken,
        expiresAt: session.expiresAt,
      }));
    } catch { /* La sesión sigue siendo utilizable en memoria. */ }
  }
}
