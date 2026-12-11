import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AccountAccessService } from '../../../core/auth/account-access.service';
import { toApiProblem } from '../../../core/auth/api-problem';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { LOGIN_PATH } from '../account-paths';

@Component({
  selector: 'app-forgot-password-page',
  imports: [ReactiveFormsModule, RouterLink, Decor, DumboLoader],
  templateUrl: './forgot-password-page.html',
  styleUrl: '../account-form.scss',
})
export class ForgotPasswordPage implements OnInit {
  private readonly accounts = inject(AccountAccessService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly loginPath = LOGIN_PATH;

  readonly email = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email, Validators.maxLength(255)] });
  readonly submitted = signal(false);
  readonly sending = signal(false);
  readonly failure = signal<string | null>(null);
  readonly sentTo = signal<string | null>(null);

  ngOnInit() {
    const prefill = this.route.snapshot.queryParamMap.get('correo');
    if (prefill) this.email.setValue(prefill);
  }

  error(): string | null {
    if (!this.email.touched && !this.submitted()) return null;
    if (this.email.hasError('required')) return 'Ingresa el correo de tu cuenta';
    if (this.email.invalid) return 'El correo no tiene un formato válido';
    return null;
  }

  submit() {
    this.submitted.set(true);
    this.failure.set(null);
    if (this.email.invalid || this.sending()) {
      document.querySelector<HTMLInputElement>('#forgot-email')?.focus();
      return;
    }
    const email = this.email.value.trim();
    this.sending.set(true);
    this.accounts.requestPasswordLink(email).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.sending.set(false);
        this.sentTo.set(email);
      },
      error: error => {
        this.sending.set(false);
        this.failure.set(toApiProblem(error).message);
      },
    });
  }

  useAnother() {
    this.sentTo.set(null);
    this.submitted.set(false);
    this.email.reset('');
  }
}
