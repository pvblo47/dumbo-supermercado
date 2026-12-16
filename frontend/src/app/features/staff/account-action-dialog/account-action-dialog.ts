import { Component, DestroyRef, ElementRef, Injector, afterNextRender, inject, input, output, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AccountSummary } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { AccountAction, ManagedAccountsService, ManagedKind } from '../../../core/staff/managed-accounts.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { ACTION_COPY, KIND_COPY, STATUS_LABEL } from '../staff-copy';

@Component({
  selector: 'app-account-action-dialog',
  imports: [DumboLoader],
  templateUrl: './account-action-dialog.html',
  styleUrls: ['../staff.scss', '../staff-form.scss'],
})
export class AccountActionDialog {
  private readonly accounts = inject(ManagedAccountsService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  readonly kind = input.required<ManagedKind>();
  readonly applied = output<string>();

  protected readonly statusLabel = STATUS_LABEL;
  protected readonly account = signal<AccountSummary | null>(null);
  protected readonly action = signal<AccountAction>('disable');
  protected readonly step = signal<'review' | 'confirm'>('review');
  protected readonly sending = signal(false);
  protected readonly problem = signal('');

  protected get copy() {
    return ACTION_COPY[this.action()];
  }

  protected get kindCopy() {
    return KIND_COPY[this.kind()];
  }

  open(account: AccountSummary, action: AccountAction) {
    this.account.set(account);
    this.action.set(action);
    this.step.set('review');
    this.problem.set('');
    if (!this.dialog().nativeElement.open) this.dialog().nativeElement.showModal();
    this.focus('#action-title');
  }

  protected confirmData() {
    this.step.set('confirm');
    this.focus('#action-cancel');
  }

  protected close(event?: Event) {
    event?.preventDefault();
    if (this.sending()) return;
    if (this.step() === 'confirm') {
      this.step.set('review');
      this.focus('#action-title');
      return;
    }
    this.dialog().nativeElement.close();
  }

  protected apply() {
    const account = this.account();
    if (!account || this.sending() || this.step() !== 'confirm') return;
    this.sending.set(true);
    this.problem.set('');
    this.accounts.apply(this.kind(), account.id, this.action()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: updated => {
        this.sending.set(false);
        this.dialog().nativeElement.close();
        const name = `${updated.firstName} ${updated.lastName}`;
        const message = this.action() === 'enable' && updated.status === 'PendingActivation'
          ? `La cuenta de ${name} nunca se activó: sigue pendiente y le reenviamos el enlace de activación.`
          : `La cuenta de ${name} ${this.copy.done}.`;
        this.applied.emit(message);
      },
      error: error => {
        this.sending.set(false);
        if (this.request.handleUnauthorized(error)) {
          this.dialog().nativeElement.close();
          return;
        }
        const problem = toApiProblem(error);
        this.problem.set(isForbidden(error) ? FORBIDDEN_MESSAGE : problem.message);
        this.step.set('review');
        this.focus('#action-title');
      },
    });
  }

  private focus(selector: string) {
    afterNextRender(() => this.dialog().nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }
}
