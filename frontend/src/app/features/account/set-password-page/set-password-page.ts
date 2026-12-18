import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AccountAccessService, PasswordTokenKind } from '../../../core/auth/account-access.service';
import { toApiProblem } from '../../../core/auth/api-problem';
import { passwordsMatch, strongPassword, WEAK_PASSWORD_MESSAGE } from '../../../core/auth/password-rules';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { FORGOT_PASSWORD_PATH, LOGIN_PATH } from '../account-paths';
import { PasswordField } from '../password-field/password-field';

type PageState = 'form' | 'missing-token' | 'expired' | 'done';

const COPY: Record<PasswordTokenKind, { kicker: string; title: string; intro: string; action: string; done: string }> = {
  activation: {
    kicker: 'ACTIVA TU CUENTA',
    title: 'Elige tu contraseña',
    intro: 'Tu cuenta fue creada por el equipo de Dumbo. Define una contraseña para activarla y empezar a comprar.',
    action: 'Activar cuenta',
    done: 'Tu cuenta está activa. Ya puedes iniciar sesión con tu correo y la contraseña que elegiste.',
  },
  reset: {
    kicker: 'RECUPERA TU ACCESO',
    title: 'Crea una contraseña nueva',
    intro: 'Elige una contraseña segura para tu cuenta. Al guardarla se cerrarán las sesiones abiertas en otros dispositivos.',
    action: 'Guardar contraseña',
    done: 'Tu contraseña se cambió. Inicia sesión con la nueva en todos tus dispositivos.',
  },
};

@Component({
  selector: 'app-set-password-page',
  imports: [ReactiveFormsModule, RouterLink, Decor, PasswordField, DumboLoader],
  templateUrl: './set-password-page.html',
  styleUrl: '../account-form.scss',
})
export class SetPasswordPage implements OnInit {
  private readonly accounts = inject(AccountAccessService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly loginPath = LOGIN_PATH;
  protected readonly forgotPath = FORGOT_PASSWORD_PATH;

  readonly kind: PasswordTokenKind = this.route.snapshot.data['kind'] === 'activation' ? 'activation' : 'reset';
  readonly copy = COPY[this.kind];

  readonly form = new FormGroup({
    password: new FormControl('', { nonNullable: true, validators: [Validators.required, strongPassword] }),
    confirm: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  }, { validators: passwordsMatch });

  readonly state = signal<PageState>('form');
  readonly submitted = signal(false);
  readonly sending = signal(false);
  readonly failure = signal<string | null>(null);
  readonly serverPasswordError = signal<string | null>(null);
  private token = '';

  ngOnInit() {
    this.token = this.route.snapshot.queryParamMap.get('token') ?? '';
    if (!this.token) {
      this.state.set('missing-token');
      return;
    }
    // El token no queda en el historial ni se envía como referer a otros sitios.
    this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
  }

  passwordError(): string | null {
    const control = this.form.controls.password;
    if (!control.touched && !this.submitted()) return null;
    if (this.serverPasswordError()) return this.serverPasswordError();
    if (control.hasError('required')) return 'Elige una contraseña';
    if (control.hasError('weakPassword')) return WEAK_PASSWORD_MESSAGE;
    return null;
  }

  confirmError(): string | null {
    const control = this.form.controls.confirm;
    if (!control.touched && !this.submitted()) return null;
    if (control.hasError('required')) return 'Repite la contraseña';
    if (this.form.hasError('mismatch')) return 'Las contraseñas no coinciden';
    return null;
  }

  submit() {
    this.submitted.set(true);
    this.failure.set(null);
    if (this.form.invalid || this.sending()) {
      const target = this.passwordError() ? 'password' : 'confirm';
      document.querySelector<HTMLInputElement>(`[data-field="${target}"] input`)?.focus();
      return;
    }
    this.sending.set(true);
    this.accounts.setPassword(this.kind, this.token, this.form.controls.password.value)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.sending.set(false);
          this.token = '';
          this.state.set('done');
        },
        error: error => {
          this.sending.set(false);
          const problem = toApiProblem(error);
          if (problem.code === 'INVALID_OR_EXPIRED_TOKEN') {
            this.state.set('expired');
          } else if (problem.fieldErrors.password?.length) {
            this.serverPasswordError.set(problem.fieldErrors.password[0]);
          } else {
            this.failure.set(problem.message);
          }
        },
      });
  }
}
