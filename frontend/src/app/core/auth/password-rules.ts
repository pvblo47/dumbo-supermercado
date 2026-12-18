import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

export const PASSWORD_MIN = 9;
export const PASSWORD_MAX = 128;
export const WEAK_PASSWORD_MESSAGE = 'La nueva contraseña no cumple los estándares de seguridad';

export interface PasswordRule { id: string; label: string; test: (value: string) => boolean; }

// Misma regla que AccountRules.IsValidPassword en el backend.
export const PASSWORD_RULES: PasswordRule[] = [
  { id: 'length', label: `Entre ${PASSWORD_MIN} y ${PASSWORD_MAX} caracteres`, test: v => v.length >= PASSWORD_MIN && v.length <= PASSWORD_MAX },
  { id: 'upper', label: 'Una letra mayúscula', test: v => v !== v.toLowerCase() },
  { id: 'lower', label: 'Una letra minúscula', test: v => v !== v.toUpperCase() },
  { id: 'digit', label: 'Un número', test: v => /[0-9]/.test(v) },
];

export function isStrongPassword(value: string): boolean {
  return PASSWORD_RULES.every(rule => rule.test(value));
}

export const strongPassword: ValidatorFn = (control: AbstractControl): ValidationErrors | null =>
  !control.value || isStrongPassword(control.value) ? null : { weakPassword: true };

/** Validador de grupo: `confirm` debe coincidir con `password`. */
export const passwordsMatch: ValidatorFn = (group: AbstractControl): ValidationErrors | null => {
  const confirm = group.get('confirm');
  if (!confirm?.value) return null;
  return group.get('password')?.value === confirm.value ? null : { mismatch: true };
};
