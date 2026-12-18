import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { exhaustMap, finalize, map, takeWhile, timer } from 'rxjs';
import { LoginResponse } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { SessionService } from '../../../core/auth/session.service';
import { CartService } from '../../../core/cart/cart.service';
import { CheckoutOrder, CheckoutReviewService } from '../../../core/cart/checkout-review.service';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { CheckoutSteps } from '../checkout-steps/checkout-steps';

type OrderResult = { owner: LoginResponse; orderId: string } & (
  | { order: CheckoutOrder; readAt: number; error?: never }
  | { error: string; order?: never }
);

const STATUS_COPY: Record<CheckoutOrder['status'], { title: string; message: string }> = {
  AwaitingPayment: { title: 'Pago por completar', message: 'Completa el pago en Webpay para confirmar tu compra.' },
  PendingVerification: { title: 'Estamos verificando tu pago', message: 'Tus productos siguen en el carrito. Podrás editarlos cuando Webpay confirme el resultado.' },
  Paid: { title: 'Compra confirmada', message: 'Tu pago está aprobado. El comprobante también se enviará a tu correo.' },
  NotCompleted: { title: 'El pago no se completó', message: 'Tus productos siguen en el carrito. Puedes volver a intentar el pago cuando quieras.' },
  ReviewRequired: { title: 'Pago en revisión', message: 'El equipo de Dumbo revisará el resultado de tu pago. Tus productos siguen en el carrito.' },
  StockIncident: { title: 'Compra en revisión por falta de stock', message: 'Webpay aprobó el pago y el equipo de Dumbo revisará la devolución.' },
  Refunded: { title: 'Devolución confirmada', message: 'Webpay confirmó la devolución del pago.' },
  CancellationRequested: { title: 'Cancelación solicitada', message: 'Estamos comprobando el resultado con Webpay. Tu carrito podrá editarse si el pago queda sin completar.' },
  Cancelled: { title: 'Operación cancelada', message: 'Tus productos siguen en el carrito. Puedes volver para editarlos o iniciar otra compra.' },
  CancellationReviewRequired: { title: 'Cancelación en revisión', message: 'El equipo de Dumbo revisará el resultado con Webpay. Tus productos siguen en el carrito.' },
};

const POLLED_STATUSES = new Set<CheckoutOrder['status']>(['AwaitingPayment', 'PendingVerification', 'CancellationRequested']);

const EXIT_COPY = {
  title: 'Saliste de Webpay',
  message: 'Estamos comprobando si el pago se anuló. Tus productos siguen en el carrito y podrás editarlos cuando termine la verificación.',
};

@Component({
  selector: 'app-checkout-confirmation-page',
  imports: [DatePipe, RouterLink, CheckoutSteps, DumboLoader],
  templateUrl: './checkout-confirmation-page.html',
  styleUrl: './checkout-confirmation-page.scss',
})
export class CheckoutConfirmationPage {
  protected readonly session = inject(SessionService);
  private readonly checkout = inject(CheckoutReviewService);
  private readonly cart = inject(CartService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly orderId = toSignal(this.route.paramMap.pipe(map(params => params.get('orderId'))));
  private readonly exitedWebpay = toSignal(this.route.queryParamMap.pipe(map(params => params.get('salida') === 'webpay')),
    { initialValue: false });
  private readonly reload = signal(0);
  private readonly response = signal<OrderResult | null>(null);
  private readonly now = toSignal(timer(0, 1000).pipe(map(() => Date.now())), { initialValue: Date.now() });
  protected readonly action = signal<'resume' | 'cancel' | null>(null);
  protected readonly checking = signal(false);
  protected readonly actionError = signal('');
  protected readonly result = computed(() => {
    const response = this.response();
    return response?.owner === this.session.current() && response?.orderId === this.orderId() ? response : null;
  });
  protected readonly heading = computed(() => this.result()?.order?.status === 'Paid' ? 'Confirmación' : 'Estado del pago');
  protected readonly loginReturn = computed(() =>
    `/compra/confirmacion/${this.orderId()}${this.exitedWebpay() ? '?salida=webpay' : ''}`);
  protected readonly copy = computed(() => {
    const status = this.result()?.order?.status;
    if (!status) return null;
    return status === 'PendingVerification' && this.exitedWebpay() ? EXIT_COPY : STATUS_COPY[status];
  });
  protected readonly formatPrice = (amount: number) => formatPrice(amount, true);
  protected readonly remaining = computed(() => {
    const order = this.result()?.order;
    return order?.status === 'AwaitingPayment' && !this.exitedWebpay()
      ? this.secondsUntil(order.webpayPaymentUntil) : null;
  });
  protected readonly countdown = computed(() => {
    const seconds = this.remaining() ?? 0;
    return [Math.floor(seconds / 60), seconds % 60].map(value => String(value).padStart(2, '0')).join(':');
  });
  protected readonly canResume = computed(() => {
    const order = this.result()?.order;
    return order?.status === 'AwaitingPayment' && !this.exitedWebpay() && !this.checkout.hasOpenedPayment(order.orderId) &&
      (this.secondsUntil(order.webpayResumeUntil) ?? 0) > 0;
  });
  protected readonly polling = computed(() => {
    const status = this.result()?.order?.status;
    return status !== undefined && POLLED_STATUSES.has(status);
  });

  constructor() {
    effect(onCleanup => {
      const owner = this.session.current();
      const orderId = this.orderId();
      const revision = this.reload();
      if (this.action() || owner?.account.role !== 'Client' || !orderId) return;

      const request = timer(0, 10000).pipe(
        exhaustMap(() => {
          this.checking.set(true);
          return this.checkout.getOrder(orderId, owner.accessToken).pipe(finalize(() => this.checking.set(false)));
        }),
        takeWhile(order => POLLED_STATUSES.has(order.status), true),
      ).subscribe({
        next: order => {
          if (!this.action() && this.reload() === revision && this.isCurrent(owner, orderId)) this.showOrder(owner, order);
        },
        error: (error: unknown) => {
          if (!this.isCurrent(owner, orderId) || this.action() || this.reload() !== revision) return;
          if (error instanceof HttpErrorResponse && error.status === 401) {
            this.session.signOut();
            return;
          }
          const message = error instanceof HttpErrorResponse && error.status === 404
            ? 'No encontramos el pedido con esta cuenta.' : toApiProblem(error).message;
          this.response.set({ owner, orderId, error: message });
        },
      });

      onCleanup(() => request.unsubscribe());
    });
  }

  protected retry() {
    const order = this.result()?.order;
    if (order?.status === 'CancellationRequested') {
      this.cancelOrder(order);
      return;
    }
    this.actionError.set('');
    this.reload.update(attempts => attempts + 1);
  }

  protected resumeWebpay(order: CheckoutOrder) {
    const owner = this.session.current();
    if (!owner || order.orderId !== this.orderId() || !this.canResume() || this.action()) return;

    this.actionError.set('');
    this.action.set('resume');
    this.checkout.startPayment(order.orderId, owner.accessToken).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.action.set(null)),
    ).subscribe({
      next: payment => {
        if (!this.isCurrent(owner, order.orderId)) return;
        try {
          this.checkout.submitPayment(payment, order.orderId);
        } catch {
          this.actionError.set('No pudimos abrir Webpay. Consulta el estado de tu pago.');
        }
      },
      error: error => {
        if (!this.isCurrent(owner, order.orderId)) return;
        if (error instanceof HttpErrorResponse && error.status === 401) {
          this.session.signOut();
          return;
        }
        this.actionError.set('No pudimos volver a Webpay. Consulta el estado de tu pago para saber cómo seguir.');
      },
    });
  }

  protected cancelOrder(order: CheckoutOrder, dialog?: HTMLDialogElement) {
    const owner = this.session.current();
    if (!owner || order.orderId !== this.orderId() || this.action() ||
        (!order.canCancel && order.status !== 'CancellationRequested')) return;

    dialog?.close();
    this.actionError.set('');
    this.action.set('cancel');
    this.checkout.cancelOrder(order.orderId, owner.accessToken).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.action.set(null)),
    ).subscribe({
      next: updated => {
        if (!this.isCurrent(owner, order.orderId)) return;
        this.reload.update(attempts => attempts + 1);
        this.showOrder(owner, updated);
      },
      error: error => {
        if (!this.isCurrent(owner, order.orderId)) return;
        if (error instanceof HttpErrorResponse && error.status === 401) {
          this.session.signOut();
          return;
        }
        this.actionError.set('No pudimos comprobar la cancelación. Consulta el estado de tu pago.');
      },
    });
  }

  private isCurrent(owner: LoginResponse, orderId: string) {
    return this.session.current() === owner && this.orderId() === orderId;
  }

  private showOrder(owner: LoginResponse, order: CheckoutOrder) {
    const previousStatus = this.result()?.order?.status;
    this.response.set({ owner, orderId: order.orderId, order, readAt: Date.now() });
    if (order.status !== previousStatus &&
        (order.status === 'Paid' || order.status === 'Cancelled' || order.status === 'NotCompleted')) {
      this.actionError.set('');
      void this.cart.refresh();
    }
  }

  private secondsUntil(deadline: string | null) {
    const result = this.result();
    if (!deadline || !result?.order) return null;

    const end = Date.parse(deadline);
    const serverTime = Date.parse(result.order.serverTime);
    if (!Number.isFinite(end) || !Number.isFinite(serverTime)) return null;
    const elapsed = Math.max(0, this.now() - result.readAt);
    return Math.max(0, Math.ceil((end - serverTime - elapsed) / 1000));
  }
}
