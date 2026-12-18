import { Component, computed, effect, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { PASSWORD_RULES } from '../../../core/auth/password-rules';

let nextId = 0;

@Component({
  selector: 'app-password-field',
  imports: [ReactiveFormsModule],
  templateUrl: './password-field.html',
  styleUrl: './password-field.scss',
})
export class PasswordField {
  readonly control = input.required<FormControl<string>>();
  readonly label = input('Contraseña');
  readonly autocomplete = input('new-password');
  readonly showRules = input(true);
  readonly invalid = input(false);
  readonly errorId = input<string | null>(null);

  readonly id = `password-${++nextId}`;
  readonly visible = signal(false);
  private readonly current = signal('');
  readonly rules = PASSWORD_RULES;
  readonly passed = computed(() => new Set(this.rules.filter(rule => rule.test(this.current())).map(rule => rule.id)));

  constructor() {
    effect(onCleanup => {
      const control = this.control();
      this.current.set(control.value);
      const changes = control.valueChanges.subscribe(value => this.current.set(value));
      onCleanup(() => changes.unsubscribe());
    });
  }

  describedBy(): string | null {
    const ids = [this.showRules() ? `${this.id}-rules` : null, this.invalid() ? this.errorId() : null].filter(Boolean);
    return ids.length ? ids.join(' ') : null;
  }
}
