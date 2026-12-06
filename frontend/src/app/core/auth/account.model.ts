export type AccountRole = 'Client' | 'Worker' | 'Admin';
export type AccountStatus = 'PendingActivation' | 'Active' | 'Disabled' | 'Deleted';

export interface AccountSummary {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  phone: string;
  role: AccountRole;
  status: AccountStatus;
}

export interface LoginResponse {
  accessToken: string;
  tokenType: 'Bearer';
  expiresAt: string;
  account: AccountSummary;
}

export interface RegisterRequest {
  email: string;
  firstName: string;
  lastName: string;
  phone: string;
  password: string;
}

export type FieldErrors = Partial<Record<keyof RegisterRequest, string[]>>;

/** Error de la API ya traducido para mostrarlo en un formulario. */
export interface ApiProblem {
  message: string;
  code: string | null;
  fieldErrors: FieldErrors;
}
