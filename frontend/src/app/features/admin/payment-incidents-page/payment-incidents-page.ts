import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { toApiProblem } from '../../../core/auth/api-problem';
import { formatDateTime, hoursSince } from '../../../core/admin/admin-dates';
import {
  INCIDENT_STATUSES,
  INCIDENTS_LIMIT,
  IncidentStatus,
  isOpenIncident,
  PAYMENT_STATUS_LABEL,
  PaymentIncident,
  PaymentIncidentsService,
} from '../../../core/admin/payment-incidents.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { CountUp } from '../../staff/motion/count-up.directive';
import { SlidingChips } from '../../staff/motion/sliding-chips.directive';

@Component({
  selector: 'app-payment-incidents-page',
  imports: [DumboLoader, CountUp, SlidingChips],
  templateUrl: './payment-incidents-page.html',
  styleUrls: ['../../staff/staff.scss', '../admin-ops.scss'],
})
export class PaymentIncidentsPage {
  private readonly incidents = inject(PaymentIncidentsService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly label = PAYMENT_STATUS_LABEL;
  protected readonly filters: (IncidentStatus | null)[] = [null, ...INCIDENT_STATUSES];
  protected readonly skeletonRows = Array.from({ length: 5 }, (_, i) => i);
  protected readonly date = formatDateTime;
  protected readonly price = (value: number) => formatPrice(value);

  protected readonly items = signal<PaymentIncident[] | null>(null);
  protected readonly failure = signal('');
  protected readonly filter = signal<IncidentStatus | null>(null);
  protected readonly checking = signal<string | null>(null);
  protected readonly leaving = signal<string | null>(null);
  protected readonly notice = signal('');
  protected readonly partial = signal(false);

  protected readonly visible = computed(() => {
    const filter = this.filter();
    return (this.items() ?? []).filter(item => !filter || item.status === filter);
  });
  protected readonly held = computed(() => (this.items() ?? []).reduce((sum, item) => sum + item.total, 0));
  protected readonly oldest = computed(() => {
    const hours = (this.items() ?? []).map(item => hoursSince(item.uncertainSince ?? item.startedAt) ?? 0);
    return hours.length ? Math.max(...hours) : 0;
  });
  protected readonly manual = computed(() => (this.items() ?? []).filter(item => !item.canConsultWebpay).length);

  constructor() {
    this.load();
  }

  protected count(status: IncidentStatus | null) {
    return (this.items() ?? []).filter(item => !status || item.status === status).length;
  }

  protected age(item: PaymentIncident) {
    const hours = hoursSince(item.uncertainSince ?? item.startedAt);
    if (hours === null) return '';
    return hours < 24 ? `hace ${hours} h` : `hace ${Math.floor(hours / 24)} d`;
  }

  protected openCount = (value: number) => `${Math.round(value)}${this.partial() ? '+' : ''}`;

  protected formatHours = (value: number) => {
    const hours = Math.round(value);
    return hours < 24 ? `${hours} h` : `${Math.floor(hours / 24)} d`;
  };

  load() {
    this.failure.set('');
    this.incidents.list().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: items => {
        this.partial.set(items.length >= INCIDENTS_LIMIT);
        this.items.set(items);
      },
      error: error => {
        if (this.request.handleUnauthorized(error)) return;
        this.failure.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  protected consult(item: PaymentIncident) {
    this.checking.set(item.orderId);
    this.incidents.review(item.orderId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: status => {
        this.checking.set(null);
        if (isOpenIncident(status)) {
          this.items.update(items => items?.map(row => row.orderId === item.orderId ? { ...row, status } : row) ?? null);
          this.notice.set(status === 'StockIncident'
            ? `El pago de la orden ${item.buyOrder} está confirmado, pero no hay stock: hay que devolverle el dinero al cliente.`
            : `La orden ${item.buyOrder} sigue como "${this.label[status]}".`);
          return;
        }
        this.notice.set(`La orden ${item.buyOrder} quedó como "${this.label[status] ?? status}" y salió de la lista.`);
        this.removeRow(item.orderId);
      },
      error: error => {
        this.checking.set(null);
        if (this.request.handleUnauthorized(error)) return;
        if (error instanceof HttpErrorResponse && error.status === 404) {
          this.notice.set(`La orden ${item.buyOrder} ya no tiene una incidencia abierta.`);
          this.removeRow(item.orderId);
          return;
        }
        this.notice.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  private removeRow(orderId: string) {
    this.leaving.set(orderId);
    setTimeout(() => {
      this.items.update(items => items?.filter(row => row.orderId !== orderId) ?? null);
      this.leaving.set(null);
      if (this.partial() && this.items()?.length === 0) this.load();
    }, 420);
  }
}
