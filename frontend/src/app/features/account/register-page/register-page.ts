import { Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { AccountAccessService } from '../../../core/auth/account-access.service';
import { AccountSummary, ApiProblem, FieldErrors, RegisterRequest } from '../../../core/auth/account.model';
import { toApiProblem } from '../../../core/auth/api-problem';
import { passwordsMatch, strongPassword, WEAK_PASSWORD_MESSAGE } from '../../../core/auth/password-rules';
import { SessionService } from '../../../core/auth/session.service';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { LOGIN_PATH } from '../account-paths';
import { PasswordField } from '../password-field/password-field';

type Field = keyof RegisterRequest | 'confirm';

const FIELD_ORDER: readonly Field[] = ['firstName', 'lastName', 'email', 'phone', 'password', 'confirm'];
const requiredText: ValidatorFn = ({ value }) =>
  typeof value === 'string' && value.trim() ? null : { required: true };

const MESSAGES: Record<Field, Record<string, string>> = {
  firstName: { required: 'Los nombres son obligatorios', maxlength: 'Usa hasta 100 caracteres' },
  lastName: { required: 'Los apellidos son obligatorios', maxlength: 'Usa hasta 100 caracteres' },
  email: { required: 'El correo es obligatorio', email: 'El correo no tiene un formato válido', maxlength: 'Usa hasta 255 caracteres' },
  phone: { required: 'El teléfono es obligatorio', pattern: 'Usa entre 8 y 20 caracteres, con números, espacios y un + inicial' },
  password: { required: 'Elige una contraseña', weakPassword: WEAK_PASSWORD_MESSAGE },
  confirm: { required: 'Repite la contraseña', mismatch: 'Las contraseñas no coinciden' },
};

@Component({
  selector: 'app-register-page',
  imports: [ReactiveFormsModule, RouterLink, Decor, PasswordField, DumboLoader],
  templateUrl: './register-page.html',
  styleUrl: '../account-form.scss',
})
export class RegisterPage {
  private readonly accounts = inject(AccountAccessService);
  private readonly session = inject(SessionService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('confirmation');
  private readonly reviewTitle = viewChild<ElementRef<HTMLElement>>('reviewTitle');
  private readonly formTitle = viewChild<ElementRef<HTMLElement>>('formTitle');
  protected readonly loginPath = LOGIN_PATH;
  protected readonly draft = signal<RegisterRequest | null>(null);

  readonly form = new FormGroup({
    firstName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    lastName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    email: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.email, Validators.maxLength(255)] }),
    phone: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.pattern(/^\+?(?=[0-9 ]*[0-9])[0-9 ]{8,20}$/)] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required, strongPassword] }),
    confirm: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  }, { validators: passwordsMatch });

  readonly submitted = signal(false);
  readonly sending = signal(false);
  readonly problem = signal<ApiProblem | null>(null);
  readonly serverErrors = signal<FieldErrors>({});
  readonly created = signal<AccountSummary | null>(null);
  protected readonly signedIn = computed(() => {
    const account = this.created();
    return account !== null && this.session.current()?.account.id === account.id;
  });

  error(field: Field): string | null {
    const control = this.form.controls[field];
    if (!control.dirty && !control.touched && !this.submitted()) return null;
    const server = field !== 'confirm' ? this.serverErrors()[field]?.[0] : undefined;
    if (server) return server;
    const errors = field === 'confirm' && this.form.hasError('mismatch') ? { mismatch: true, ...control.errors } : control.errors;
    if (!errors) return null;
    const key = Object.keys(errors).find(k => MESSAGES[field][k]) ?? Object.keys(errors)[0];
    return MESSAGES[field][key] ?? 'Revisa este dato';
  }

  clearServerError(field: keyof RegisterRequest) {
    if (!this.serverErrors()[field]) return;
    const { [field]: _, ...rest } = this.serverErrors();
    this.serverErrors.set(rest);
    if (Object.keys(rest).length === 0) this.problem.set(null);
  }

  submit() {
    if (this.sending()) return;
    this.submitted.set(true);
    if (FIELD_ORDER.some(field => this.error(field))) {
      this.focusFirstError();
      return;
    }
    this.problem.set(null);
    const { confirm: _, ...value } = this.form.getRawValue();
    this.draft.set({
      ...value,
      email: value.email.trim(),
      firstName: value.firstName.trim(),
      lastName: value.lastName.trim(),
      phone: value.phone.trim(),
    });
    afterNextRender(() => this.reviewTitle()?.nativeElement.focus(), { injector: this.injector });
  }

  protected confirmData() {
    if (this.draft() && !this.dialog().nativeElement.open) this.dialog().nativeElement.showModal();
  }

  protected editData() {
    this.draft.set(null);
    afterNextRender(() => this.formTitle()?.nativeElement.focus(), { injector: this.injector });
  }

  protected cancelConfirmation(event?: Event) {
    event?.preventDefault();
    if (!this.sending()) this.dialog().nativeElement.close();
  }

  protected createAccount() {
    const request = this.draft();
    if (!request || !this.dialog().nativeElement.open || this.sending()) return;

    this.sending.set(true);
    this.accounts.register(request).pipe(
      switchMap(account => this.session.login(request.email, request.password).pipe(
        map(() => account),
        // El alta ya persistió. Una falla de sesión debe ofrecer el acceso manual.
        catchError(() => of(account)),
      )),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe({
      next: account => {
        this.sending.set(false);
        this.dialog().nativeElement.close();
        this.draft.set(null);
        this.form.reset();
        this.created.set(account);
      },
      error: error => {
        this.sending.set(false);
        const problem = toApiProblem(error);
        this.serverErrors.set(problem.fieldErrors);
        this.problem.set(problem);
        this.dialog().nativeElement.close();
        this.draft.set(null);
        afterNextRender(() => {
          if (Object.keys(problem.fieldErrors).length) this.focusFirstError();
          else this.formTitle()?.nativeElement.focus();
        }, { injector: this.injector });
      },
    });
  }

  private focusFirstError() {
    const first = FIELD_ORDER.find(field => this.error(field));
    if (first) document.querySelector<HTMLInputElement>(`[data-field="${first}"] input`)?.focus();
  }
}
