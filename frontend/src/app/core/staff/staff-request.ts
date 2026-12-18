import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { SessionService } from '../auth/session.service';

@Injectable({ providedIn: 'root' })
export class StaffRequest {
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);

  options() {
    const token = this.session.current()?.accessToken ?? '';
    return { headers: new HttpHeaders({ Authorization: `Bearer ${token}` }) };
  }

  /** Cierra la sesión y lleva al login si la API rechazó el token. */
  handleUnauthorized(error: unknown): boolean {
    if (!(error instanceof HttpErrorResponse) || error.status !== 401) return false;
    const back = this.router.url;
    this.session.signOut();
    void this.router.navigate(['/login'], { queryParams: { volver: back } });
    return true;
  }
}

export function isForbidden(error: unknown) {
  return error instanceof HttpErrorResponse && error.status === 403;
}

export const FORBIDDEN_MESSAGE = 'Tu cuenta no tiene permiso para esta acción.';
