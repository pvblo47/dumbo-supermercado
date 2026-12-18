import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { toApiProblem } from '../../../core/auth/api-problem';
import { formatDateTime } from '../../../core/admin/admin-dates';
import { EMAIL_KIND_LABEL, EmailKind, FAILED_EMAILS_LIMIT, FailedEmail, FailedEmailsService } from '../../../core/admin/failed-emails.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { CountUp } from '../../staff/motion/count-up.directive';
import { SlidingChips } from '../../staff/motion/sliding-chips.directive';

const GONE_CODES = ['EMAIL_NOT_FOUND', 'EMAIL_NOT_FAILED'];

@Component({
  selector: 'app-failed-emails-page',
  imports: [DumboLoader, CountUp, SlidingChips],
  templateUrl: './failed-emails-page.html',
  styleUrls: ['../../staff/staff.scss', '../admin-ops.scss'],
})
export class FailedEmailsPage {
  private readonly emails = inject(FailedEmailsService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly kindLabel = EMAIL_KIND_LABEL;
  protected readonly filters: (EmailKind | null)[] = [null, 'AccountActivation', 'PasswordReset', 'PurchaseReceipt'];
  protected readonly skeletonRows = Array.from({ length: 5 }, (_, i) => i);
  protected readonly date = formatDateTime;

  protected readonly items = signal<FailedEmail[] | null>(null);
  protected readonly failure = signal('');
  protected readonly filter = signal<EmailKind | null>(null);
  protected readonly retrying = signal<string | null>(null);
  protected readonly leaving = signal<string | null>(null);
  protected readonly notice = signal('');
  protected readonly partial = signal(false);

  protected readonly visible = computed(() => {
    const filter = this.filter();
    return (this.items() ?? []).filter(item => !filter || item.kind === filter);
  });

  protected totalCount = (value: number) => `${Math.round(value)}${this.partial() ? '+' : ''}`;

  constructor() {
    this.load();
  }

  protected count(kind: EmailKind | null) {
    return (this.items() ?? []).filter(item => !kind || item.kind === kind).length;
  }

  load() {
    this.failure.set('');
    this.emails.list().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: items => {
        this.partial.set(items.length >= FAILED_EMAILS_LIMIT);
        this.items.set(items);
      },
      error: error => {
        if (this.request.handleUnauthorized(error)) return;
        this.failure.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  protected retry(item: FailedEmail) {
    this.retrying.set(item.id);
    this.emails.retry(item.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: message => {
        this.retrying.set(null);
        this.notice.set(`${message} Destinatario: ${item.toEmail}.`);
        this.removeRow(item.id);
      },
      error: error => {
        this.retrying.set(null);
        if (this.request.handleUnauthorized(error)) return;
        const problem = toApiProblem(error);
        this.notice.set(isForbidden(error) ? FORBIDDEN_MESSAGE : problem.message);
        if (problem.code && GONE_CODES.includes(problem.code)) this.removeRow(item.id);
      },
    });
  }

  private removeRow(id: string) {
    this.leaving.set(id);
    setTimeout(() => {
      this.items.update(items => items?.filter(row => row.id !== id) ?? null);
      this.leaving.set(null);
      if (this.partial() && this.items()?.length === 0) this.load();
    }, 420);
  }
}
