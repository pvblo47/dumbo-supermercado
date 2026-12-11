import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, finalize, switchMap } from 'rxjs';
import { LoginResponse } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { SessionService } from '../../../core/auth/session.service';
import { CheckoutReview, CheckoutReviewService } from '../../../core/cart/checkout-review.service';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { CheckoutSteps } from '../checkout-steps/checkout-steps';

type ReviewResult =
  | { owner: LoginResponse; review: CheckoutReview; error?: never }
  | { owner: LoginResponse; error: string; review?: never };

@Component({
  selector: 'app-checkout-review-page',
  imports: [RouterLink, CheckoutSteps, DumboLoader],
  templateUrl: './checkout-review-page.html',
  styleUrl: './checkout-review-page.scss',
})
export class CheckoutReviewPage {
  private readonly checkout = inject(CheckoutReviewService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly session = inject(SessionService);
  private readonly response = signal<ReviewResult | null>(null);
  private readonly retryCount = signal(0);

  protected readonly result = computed(() => {
    const response = this.response();
    return response?.owner === this.session.current() ? response : null;
  });
  protected readonly formatPrice = (amount: number) => formatPrice(amount, true);
  protected readonly sending = signal(false);
  protected readonly paymentError = signal('');
  protected readonly preparedOrderId = signal<string | null>(null);

  constructor() {
    effect(onCleanup => {
      const owner = this.session.current();
      this.retryCount();
      this.response.set(null);
      this.paymentError.set('');
      this.preparedOrderId.set(null);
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

  protected validAmount(total: number) {
    return Number.isSafeInteger(total) && total > 0;
  }

  protected pay(review: CheckoutReview, confirmation: HTMLDialogElement) {
    const owner = this.session.current();
    if (owner?.account.role !== 'Client' || this.sending() || !review.paymentEnabled || !review.canProceed ||
        !this.validAmount(review.cart.total)) return;

    confirmation.close();
    if (review.activeOrderId && this.checkout.hasOpenedPayment(review.activeOrderId)) {
      void this.router.navigate(['/compra/confirmacion', review.activeOrderId]);
      return;
    }

    this.paymentError.set('');
    this.sending.set(true);
    let orderId: string | undefined;

    this.checkout.reserve(review.cart.total, owner.accessToken).pipe(
      switchMap(order => {
        if (this.session.current() !== owner) return EMPTY;
        orderId = order.orderId;
        this.preparedOrderId.set(orderId);
        return this.checkout.startPayment(order.orderId, owner.accessToken);
      }),
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.sending.set(false)),
    ).subscribe({
      next: async payment => {
        if (this.session.current() !== owner || !orderId) return;
        try {
          const showingStatus = await this.router.navigate(['/compra/confirmacion', orderId]);
          if (showingStatus && this.session.current() === owner) this.checkout.submitPayment(payment, orderId);
        } catch {
          this.paymentError.set('No pudimos abrir Webpay. Revisa el estado de tu pedido antes de intentar nuevamente.');
        }
      },
      error: error => {
        if (this.session.current() !== owner) return;
        if (error instanceof HttpErrorResponse && error.status === 401) {
          this.session.signOut();
          return;
        }
        const problem = toApiProblem(error);
        if (orderId && (problem.code === 'PAYMENT_PENDING' || !(error instanceof HttpErrorResponse))) {
          void this.router.navigate(['/compra/confirmacion', orderId]);
          return;
        }
        this.paymentError.set(problem.message);
      },
    });
  }
}
