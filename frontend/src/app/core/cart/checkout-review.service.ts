import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { CartSummary } from './cart.service';

export interface CheckoutReview {
  cart: CartSummary;
  canProceed: boolean;
  issue: { code: 'CART_EMPTY' | 'INSUFFICIENT_STOCK'; message: string } | null;
}

@Injectable({ providedIn: 'root' })
export class CheckoutReviewService {
  private readonly http = inject(HttpClient);

  getReview(accessToken: string) {
    const headers = new HttpHeaders({ Authorization: `Bearer ${accessToken}` });
    return this.http.get<CheckoutReview>(`${environment.apiBaseUrl}/checkout/review`, { headers })
      .pipe(timeout(10000));
  }
}
