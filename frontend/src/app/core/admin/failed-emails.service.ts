import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { StaffRequest } from '../staff/staff-request';

export type EmailKind = 'AccountActivation' | 'PasswordReset' | 'PurchaseReceipt';

export interface FailedEmail {
  id: string;
  userId: string;
  toEmail: string;
  kind: EmailKind;
  attemptCount: number;
  lastError: string | null;
  createdAt: string;
  firstFailedAt: string | null;
}

export const EMAIL_KIND_LABEL: Record<EmailKind, string> = {
  AccountActivation: 'Activación de cuenta',
  PasswordReset: 'Recuperar contraseña',
  PurchaseReceipt: 'Comprobante de compra',
};

export const FAILED_EMAILS_LIMIT = 100;

const OUTBOX_URL = `${environment.apiBaseUrl}/admin/email-outbox`;

@Injectable({ providedIn: 'root' })
export class FailedEmailsService {
  private readonly http = inject(HttpClient);
  private readonly request = inject(StaffRequest);

  list() {
    return this.http.get<{ items: FailedEmail[] }>(`${OUTBOX_URL}/failed`, this.request.options())
      .pipe(timeout(10000), map(body => body.items));
  }

  retry(id: string) {
    return this.http.post<{ message: string }>(`${OUTBOX_URL}/${encodeURIComponent(id)}/retry`, null, this.request.options())
      .pipe(timeout(10000), map(body => body.message));
  }
}
