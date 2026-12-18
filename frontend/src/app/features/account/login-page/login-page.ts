import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toApiProblem } from '../../../core/auth/api-problem';
import { SessionService } from '../../../core/auth/session.service';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { FORGOT_PASSWORD_PATH, REGISTER_PATH } from '../account-paths';
import { PasswordField } from '../password-field/password-field';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink, Decor, PasswordField, DumboLoader],
  templateUrl: './login-page.html',
  styleUrl: '../account-form.scss',
})
export class LoginPage {
  private readonly session = inject(SessionService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly registerPath = REGISTER_PATH;
  protected readonly forgotPath = FORGOT_PASSWORD_PATH;
  protected readonly sending = signal(false);
  protected readonly problem = signal('');
  protected readonly form = new FormGroup({
    email: new FormControl(this.route.snapshot.queryParamMap.get('correo') ?? '', {
      nonNullable: true,
      validators: [Validators.required, Validators.email, Validators.maxLength(255)],
    }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  protected submit() {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.sending()) return;
    this.problem.set('');
    this.sending.set(true);
    const { email, password } = this.form.getRawValue();

    this.session.login(email.trim(), password).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: account => {
        const destination = this.route.snapshot.queryParamMap.get('volver');
        // Solo rutas internas de la tienda. El carrito nunca se modifica al volver del login.
        const safe = destination && /^\/(?:catalogo(?:\/producto\/[0-9]+)?|carrito|favoritos|gestion\/(?:clientes|trabajadores|productos\/(?:nuevo|carga-masiva))|compra\/(?:revision|confirmacion\/[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}))(?:\?|$)/i.test(destination)
          ? destination : (account?.role === 'Admin' || account?.role === 'Worker' ? '/gestion' : '/catalogo');
        void this.router.navigateByUrl(safe).finally(() => this.sending.set(false));
      },
      error: error => {
        this.problem.set(toApiProblem(error).message);
        this.sending.set(false);
      },
    });
  }
}
