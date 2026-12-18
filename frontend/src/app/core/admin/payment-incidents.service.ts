import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { StaffRequest } from '../staff/staff-request';

export type IncidentStatus = 'ReviewRequired' | 'StockIncident' | 'CancellationReviewRequired' | 'WebpayAbortReviewRequired';

export interface PaymentIncident {
  orderId: string;
  status: IncidentStatus;
  buyOrder: string;
  total: number;
  startedAt: string | null;
  uncertainSince: string | null;
  canConsultWebpay: boolean;
}

export const INCIDENT_STATUSES: IncidentStatus[] = ['ReviewRequired', 'StockIncident', 'CancellationReviewRequired', 'WebpayAbortReviewRequired'];

export const PAYMENT_STATUS_LABEL: Record<string, string> = {
  AwaitingPayment: 'Esperando pago',
  PendingVerification: 'En verificación',
  Paid: 'Pagada',
  NotCompleted: 'No completada',
  ReviewRequired: 'Pago por revisar',
  StockIncident: 'Pagada sin stock',
  Refunded: 'Devuelta',
  CancellationRequested: 'Anulación solicitada',
  Cancelled: 'Anulada',
  CancellationReviewRequired: 'Anulación por revisar',
  WebpayAbortReported: 'Abandono informado',
  WebpayAbortReviewRequired: 'Abandono por revisar',
};

export function isOpenIncident(status: string): status is IncidentStatus {
  return (INCIDENT_STATUSES as string[]).includes(status);
}

export const INCIDENTS_LIMIT = 100;

const INCIDENTS_URL = `${environment.apiBaseUrl}/admin/payments/incidents`;

@Injectable({ providedIn: 'root' })
export class PaymentIncidentsService {
  private readonly http = inject(HttpClient);
  private readonly request = inject(StaffRequest);

  list() {
    return this.http.get<PaymentIncident[]>(INCIDENTS_URL, this.request.options()).pipe(timeout(10000));
  }

  review(orderId: string) {
    return this.http.post<{ orderId: string; status: string }>(
      `${INCIDENTS_URL}/${encodeURIComponent(orderId)}/review`, null, this.request.options(),
    ).pipe(timeout(30000), map(result => result.status));
  }
}
