import { HttpClient, HttpHeaders } from '@angular/common/http';
import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import { timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { CartSummary } from './cart.service';

export interface CheckoutReview {
  cart: CartSummary;
  canProceed: boolean;
  issue: { code: 'CART_EMPTY' | 'INSUFFICIENT_STOCK'; message: string } | null;
  paymentEnabled: boolean;
  activeOrderId: string | null;
}

export interface CheckoutOrder {
  orderId: string;
  status: 'AwaitingPayment' | 'PendingVerification' | 'Paid' | 'NotCompleted' | 'ReviewRequired' | 'StockIncident' |
    'Refunded' | 'CancellationRequested' | 'Cancelled' | 'CancellationReviewRequired';
  total: number;
  currency: 'CLP';
  reservedUntil: string;
  paidAt: string | null;
  authorizationCode: string | null;
  lines: { sku: string; name: string; quantity: number; unitPrice: number; lineTotal: number }[];
  serverTime: string;
  webpayPaymentUntil: string | null;
  webpayResumeUntil: string | null;
  canCancel: boolean;
}

interface WebpayForm {
  token: string;
  url: string;
}

const CHECKOUT_URL = `${environment.apiBaseUrl}/checkout`;
const WEBPAY_OPENED_ORDER = 'dumbo.webpay.openedOrder';

@Injectable({ providedIn: 'root' })
export class CheckoutReviewService {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly openedOrderId = signal(this.readOpenedOrder());

  getReview(accessToken: string) {
    return this.http.get<CheckoutReview>(`${CHECKOUT_URL}/review`, this.options(accessToken))
      .pipe(timeout(10000));
  }

  reserve(confirmedTotal: number, accessToken: string) {
    return this.http.post<{ orderId: string }>(`${CHECKOUT_URL}/orders`, { confirmedTotal }, this.options(accessToken))
      .pipe(timeout(10000));
  }

  startPayment(orderId: string, accessToken: string) {
    return this.http.post<WebpayForm>(`${CHECKOUT_URL}/orders/${encodeURIComponent(orderId)}/webpay`, null,
      this.options(accessToken)).pipe(timeout(22000));
  }

  getOrder(orderId: string, accessToken: string) {
    return this.http.get<CheckoutOrder>(`${CHECKOUT_URL}/orders/${encodeURIComponent(orderId)}`, this.options(accessToken))
      .pipe(timeout(10000));
  }

  cancelOrder(orderId: string, accessToken: string) {
    return this.http.post<CheckoutOrder>(`${CHECKOUT_URL}/orders/${encodeURIComponent(orderId)}/cancel`, null,
      this.options(accessToken)).pipe(timeout(22000));
  }

  hasOpenedPayment(orderId: string) {
    return this.openedOrderId() === orderId;
  }

  submitPayment(payment: WebpayForm, orderId: string) {
    if (this.hasOpenedPayment(orderId)) throw new Error('Este intento ya se envió a Webpay.');

    const destination = new URL(payment.url);
    if (destination.origin !== 'https://webpay3gint.transbank.cl' || destination.username || destination.password ||
        !/^[A-Za-z0-9_-]{1,128}$/.test(payment.token)) {
      throw new Error('Respuesta de Webpay inválida.');
    }

    const form = this.document.createElement('form');
    form.hidden = true;
    form.method = 'post';
    form.action = destination.href;
    const token = this.document.createElement('input');
    token.type = 'hidden';
    token.name = 'token_ws';
    token.value = payment.token;
    form.append(token);
    this.document.body.append(form);
    form.submit();
    this.openedOrderId.set(orderId);
    try {
      this.document.defaultView?.sessionStorage.setItem(WEBPAY_OPENED_ORDER, orderId);
    } catch { /* The current page still remembers the handoff if storage is unavailable. */ }
  }

  private readOpenedOrder(): string | null {
    try {
      return this.document.defaultView?.sessionStorage.getItem(WEBPAY_OPENED_ORDER) ?? null;
    } catch {
      return null;
    }
  }

  private options(accessToken: string) {
    return { headers: new HttpHeaders({ Authorization: `Bearer ${accessToken}` }) };
  }
}
