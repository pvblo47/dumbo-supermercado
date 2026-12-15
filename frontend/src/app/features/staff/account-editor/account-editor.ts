import { Component, DestroyRef, ElementRef, Injector, afterNextRender, inject, input, output, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { AccountSummary } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { AccountInput, ManagedAccountsService, ManagedKind } from '../../../core/staff/managed-accounts.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { KIND_COPY } from '../staff-copy';

type Field = keyof AccountInput;
type Step = 'form' | 'review' | 'confirm';

const FIELD_ORDER: readonly Field[] = ['firstName', 'lastName', 'email', 'phone'];
const requiredText: ValidatorFn = ({ value }) =>
  typeof value === 'string' && value.trim() ? null : { required: true };

const MESSAGES: Record<Field, Record<string, string>> = {
  firstName: { required: 'Los nombres son obligatorios', maxlength: 'Usa hasta 100 caracteres' },
  lastName: { required: 'Los apellidos son obligatorios', maxlength: 'Usa hasta 100 caracteres' },
  email: { required: 'El correo es obligatorio', email: 'El correo no tiene un formato válido', maxlength: 'Usa hasta 255 caracteres' },
  phone: { required: 'El teléfono es obligatorio', pattern: 'Usa entre 8 y 20 caracteres, con números, espacios y un + inicial' },
};

@Component({
  selector: 'app-account-editor',
  imports: [ReactiveFormsModule, DumboLoader],
  templateUrl: './account-editor.html',
  styleUrls: ['../staff.scss', '../staff-form.scss'],
})
export class AccountEditor {
  private readonly accounts = inject(ManagedAccountsService);
  private readonly request = inject(StaffRequest);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  readonly kind = input.required<ManagedKind>();
  readonly saved = output<{ account: AccountSummary; created: boolean }>();

  protected readonly target = signal<AccountSummary | null>(null);
  protected readonly step = signal<Step>('form');
  protected readonly draft = signal<AccountInput | null>(null);
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly problem = signal('');
  protected readonly serverErrors = signal<Partial<Record<Field, string[]>>>({});

  protected readonly form = new FormGroup({
    firstName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    lastName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    email: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.email, Validators.maxLength(255)] }),
    phone: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.pattern(/^\+?(?=[0-9 ]*[0-9])[0-9 ]{8,20}$/)] }),
  });

  protected get copy() {
    return KIND_COPY[this.kind()];
  }

  open(account: AccountSummary | null) {
    this.target.set(account);
    this.form.reset(account
      ? { firstName: account.firstName, lastName: account.lastName, email: account.email, phone: account.phone }
      : undefined);
    this.step.set('form');
    this.draft.set(null);
    this.submitted.set(false);
    this.problem.set('');
    this.serverErrors.set({});
    if (!this.dialog().nativeElement.open) this.dialog().nativeElement.showModal();
    this.focus('[data-field="firstName"] input');
  }

  protected error(field: Field): string | null {
    const control = this.form.controls[field];
    if (!control.dirty && !control.touched && !this.submitted()) return null;
    const server = this.serverErrors()[field]?.[0];
    if (server) return server;
    if (!control.errors) return null;
    const key = Object.keys(control.errors).find(k => MESSAGES[field][k]) ?? Object.keys(control.errors)[0];
    return MESSAGES[field][key] ?? 'Revisa este dato';
  }

  protected clearServerError(field: Field) {
    if (!this.serverErrors()[field]) return;
    const { [field]: _, ...rest } = this.serverErrors();
    this.serverErrors.set(rest);
  }

  protected review() {
    this.submitted.set(true);
    const first = FIELD_ORDER.find(field => this.error(field));
    if (first) {
      this.focus(`[data-field="${first}"] input`);
      return;
    }
    const value = this.form.getRawValue();
    const draft = {
      firstName: value.firstName.trim(),
      lastName: value.lastName.trim(),
      email: value.email.trim(),
      phone: value.phone.trim(),
    };
    const current = this.target();
    if (current && FIELD_ORDER.every(field => current[field] === draft[field])) {
      this.problem.set('No hay cambios que guardar.');
      return;
    }
    this.problem.set('');
    this.draft.set(draft);
    this.step.set('review');
    this.focus('#editor-step-title');
  }

  protected changed(field: Field) {
    const current = this.target();
    return !!current && current[field] !== this.draft()?.[field];
  }

  protected confirmData() {
    this.step.set('confirm');
    this.focus('#editor-confirm-cancel');
  }

  protected back() {
    if (this.sending()) return;
    this.step.set('form');
    this.focus('[data-field="firstName"] input');
  }

  protected close(event?: Event) {
    event?.preventDefault();
    if (this.sending()) return;
    if (this.step() === 'confirm') {
      this.step.set('review');
      this.focus('#editor-step-title');
      return;
    }
    this.dialog().nativeElement.close();
  }

  protected save() {
    const draft = this.draft();
    if (!draft || this.sending() || this.step() !== 'confirm') return;
    const current = this.target();
    this.sending.set(true);
    const request = current
      ? this.accounts.update(this.kind(), current.id, draft)
      : this.accounts.create(this.kind(), draft);

    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: account => {
        this.sending.set(false);
        this.dialog().nativeElement.close();
        this.saved.emit({ account, created: !current });
      },
      error: error => {
        this.sending.set(false);
        if (this.request.handleUnauthorized(error)) {
          this.dialog().nativeElement.close();
          return;
        }
        const problem = toApiProblem(error);
        this.serverErrors.set(problem.fieldErrors as Partial<Record<Field, string[]>>);
        const onFields = FIELD_ORDER.some(field => problem.fieldErrors[field]);
        this.problem.set(isForbidden(error) ? FORBIDDEN_MESSAGE : onFields ? '' : problem.message);
        this.step.set('form');
        const first = FIELD_ORDER.find(field => this.serverErrors()[field]);
        this.focus(first ? `[data-field="${first}"] input` : '#editor-step-title');
      },
    });
  }

  private focus(selector: string) {
    afterNextRender(() => this.dialog().nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }
}
