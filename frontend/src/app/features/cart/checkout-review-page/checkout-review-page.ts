import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LoginResponse } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { SessionService } from '../../../core/auth/session.service';
import { CheckoutReview, CheckoutReviewService } from '../../../core/cart/checkout-review.service';
import { Decor } from '../../../shared/decor/decor';
import { FallbackImageDirective } from '../../../shared/fallback-image.directive';
import { formatPrice } from '../../../shared/format-price';

type ReviewResult =
  | { owner: LoginResponse; review: CheckoutReview; error?: never }
  | { owner: LoginResponse; error: string; review?: never };

@Component({
  selector: 'app-checkout-review-page',
  imports: [RouterLink, Decor, FallbackImageDirective],
  templateUrl: './checkout-review-page.html',
  styleUrls: ['../cart-page/cart-page.scss', './checkout-review-page.scss'],
})
export class CheckoutReviewPage {
  private readonly checkout = inject(CheckoutReviewService);
  protected readonly session = inject(SessionService);
  private readonly response = signal<ReviewResult | null>(null);
  private readonly retryCount = signal(0);

  protected readonly result = computed(() => {
    const response = this.response();
    return response?.owner === this.session.current() ? response : null;
  });
  protected readonly formatPrice = (amount: number) => formatPrice(amount, true);

  constructor() {
    effect(onCleanup => {
      const owner = this.session.current();
      this.retryCount();
      this.response.set(null);
      if (owner?.account.role !== 'Client') return;

      const request = this.checkout.getReview(owner.accessToken).subscribe({
        next: review => this.response.set({ owner, review }),
        error: error => {
          if (this.session.current() !== owner) return;
          if (error instanceof HttpErrorResponse && error.status === 401) {
            this.session.signOut();
          } else {
            const message = error instanceof HttpErrorResponse && error.status === 403
              ? 'La revisión de compra requiere una cuenta de cliente.'
              : toApiProblem(error).message;
            this.response.set({ owner, error: message });
          }
        },
      });
      onCleanup(() => request.unsubscribe());
    });
  }

  protected retry() {
    this.retryCount.update(count => count + 1);
  }
}
