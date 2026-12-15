import { Component, DestroyRef, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { debounceTime, distinctUntilChanged, Subject, Subscription } from 'rxjs';
import { AccountSummary } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import {
  AccountAction,
  AccountPage,
  ListedStatus,
  ManagedAccountsService,
  ManagedKind,
} from '../../../core/staff/managed-accounts.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { SlidingChips } from '../motion/sliding-chips.directive';
import { StaffHero } from '../staff-hero/staff-hero';
import { AccountActionDialog } from '../account-action-dialog/account-action-dialog';
import { AccountEditor } from '../account-editor/account-editor';
import { KIND_COPY, STATUS_LABEL } from '../staff-copy';

const PAGE_SIZE = 20;

interface StatusFilter {
  value: ListedStatus | null;
  label: string;
}

const STATUS_FILTERS: StatusFilter[] = [
  { value: null, label: 'Todas' },
  { value: 'Active', label: 'Activas' },
  { value: 'PendingActivation', label: 'Pendientes' },
  { value: 'Disabled', label: 'Deshabilitadas' },
];

@Component({
  selector: 'app-accounts-page',
  imports: [StaffHero, DumboLoader, AccountEditor, AccountActionDialog, SlidingChips],
  templateUrl: './accounts-page.html',
  styleUrls: ['../staff.scss', './accounts-page.scss'],
})
export class AccountsPage {
  private readonly accounts = inject(ManagedAccountsService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);
  private readonly editor = viewChild.required(AccountEditor);
  private readonly actionDialog = viewChild.required(AccountActionDialog);
  private readonly searchInput = new Subject<string>();
  private loading?: Subscription;

  protected readonly kind: ManagedKind = inject(ActivatedRoute).snapshot.data['kind'] ?? 'clients';
  protected readonly copy = KIND_COPY[this.kind];
  protected readonly statusLabel = STATUS_LABEL;
  protected place(event: MouseEvent, panel: HTMLElement) {
    const rect = (event.currentTarget as HTMLElement).getBoundingClientRect();
    panel.style.left = Math.max(8, Math.min(rect.right - 232, window.innerWidth - 248)) + 'px';
    panel.style.top = Math.max(8, rect.bottom + 175 > window.innerHeight ? rect.top - 170 : rect.bottom + 6) + 'px';
  }

  protected readonly statusFilters = STATUS_FILTERS;
  protected readonly skeletonRows = Array.from({ length: 6 }, (_, i) => i);

  protected readonly search = signal('');
  protected readonly status = signal<ListedStatus | null>(null);
  protected readonly deleted = signal(false);
  protected readonly page = signal(1);
  protected readonly result = signal<AccountPage | null>(null);
  protected readonly busy = signal(false);
  protected readonly failure = signal('');
  protected readonly notice = signal('');
  protected readonly lastActed = signal<string | null>(null);
  protected readonly resending = signal<string | null>(null);

  protected readonly totalPages = computed(() => {
    const result = this.result();
    return result ? Math.max(1, Math.ceil(result.total / result.pageSize)) : 1;
  });
  protected readonly filtered = computed(() => !!this.search().trim() || this.status() !== null);

  constructor() {
    this.searchInput.pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed()).subscribe(value => {
      this.search.set(value);
      this.page.set(1);
      this.load();
    });
    this.destroyRef.onDestroy(() => this.loading?.unsubscribe());
    this.load();
  }

  protected onSearch(value: string) {
    this.searchInput.next(value);
  }

  protected clearFilters(input: HTMLInputElement) {
    input.value = '';
    this.searchInput.next('');
    this.search.set('');
    this.status.set(null);
    this.page.set(1);
    this.load();
  }

  protected selectStatus(value: ListedStatus | null) {
    if (this.status() === value) return;
    this.status.set(value);
    this.page.set(1);
    this.load();
  }

  protected showDeleted(deleted: boolean) {
    if (this.deleted() === deleted) return;
    this.deleted.set(deleted);
    this.status.set(null);
    this.page.set(1);
    this.result.set(null);
    this.load();
  }

  protected goTo(page: number) {
    if (page < 1 || page > this.totalPages() || page === this.page()) return;
    this.page.set(page);
    this.load();
  }

  protected load() {
    this.loading?.unsubscribe();
    this.busy.set(true);
    this.failure.set('');
    this.loading = this.accounts.list(this.kind, {
      search: this.search(),
      status: this.status(),
      page: this.page(),
      pageSize: PAGE_SIZE,
      deleted: this.deleted(),
    }).subscribe({
      next: result => {
        this.busy.set(false);
        const lastPage = Math.max(1, Math.ceil(result.total / result.pageSize));
        if (result.items.length === 0 && result.total > 0 && this.page() > lastPage) {
          this.page.set(lastPage);
          this.load();
          return;
        }
        this.result.set(result);
      },
      error: error => {
        this.busy.set(false);
        if (this.request.handleUnauthorized(error)) return;
        this.failure.set(isForbidden(error) ? FORBIDDEN_MESSAGE : toApiProblem(error).message);
      },
    });
  }

  protected create() {
    this.notice.set('');
    this.editor().open(null);
  }

  protected edit(account: AccountSummary) {
    this.notice.set('');
    this.editor().open(account);
  }

  protected act(account: AccountSummary, action: AccountAction) {
    this.notice.set('');
    this.lastActed.set(account.id);
    this.actionDialog().open(account, action);
  }

  protected resend(account: AccountSummary) {
    if (this.resending()) return;
    this.notice.set('');
    this.resending.set(account.id);
    this.accounts.resendActivation(this.kind, account.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.resending.set(null);
        this.notice.set(`Enviamos un nuevo enlace de activación a ${account.email}.`);
      },
      error: error => {
        this.resending.set(null);
        if (this.request.handleUnauthorized(error)) return;
        const problem = toApiProblem(error);
        this.notice.set(isForbidden(error) ? FORBIDDEN_MESSAGE : problem.message);
        if (problem.code === 'ACCOUNT_NOT_PENDING' || problem.code === this.copy.notFound) this.load();
      },
    });
  }

  protected saved(event: { account: AccountSummary; created: boolean }) {
    const name = `${event.account.firstName} ${event.account.lastName}`;
    this.notice.set(event.created
      ? `Registramos a ${name}. Le enviamos un correo a ${event.account.email} para que active su cuenta.`
      : `Guardamos los cambios de ${name}.`);
    this.load();
  }

  protected applied(message: string) {
    this.notice.set(message);
    this.load();
  }
}
