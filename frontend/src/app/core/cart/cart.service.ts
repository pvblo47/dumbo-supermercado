import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, TimeoutError, firstValueFrom, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { LoginResponse } from '../auth/account.model';
import { toApiProblem } from '../auth/api-problem';
import { SessionService } from '../auth/session.service';

export interface CartLine {
  productId: number;
  sku: string;
  name: string;
  presentation: string;
  imageUrl: string | null;
  unitPrice: number;
  availableStock: number;
  quantity: number;
  lineTotal: number;
}

export interface CartSummary {
  items: CartLine[];
  itemCount: number;
  total: number;
  currency: 'CLP';
  activeOrderId?: string | null;
}

interface CartNotice {
  kind: 'added' | 'error';
  message: string;
}

export type CartOperation =
  | { kind: 'refresh' | 'clear' }
  | { kind: 'add' | 'quantity' | 'remove'; productId: number };

const CART_URL = `${environment.apiBaseUrl}/cart`;
const EMPTY_CART: CartSummary = { items: [], itemCount: 0, total: 0, currency: 'CLP' };

@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionService);
  private readonly summary = signal(EMPTY_CART);
  private readonly operation = signal<CartOperation | null>(null);
  private readonly ready = signal(false);
  private readonly failure = signal('');
  private readonly feedback = signal<CartNotice | null>(null);
  private readonly owner = signal<LoginResponse | null>(null);
  private readonly customer = computed(() => {
    const session = this.session.current();
    return session?.account.role === 'Client' ? session : null;
  });
  private readonly current = computed(() => this.owner() === this.customer() ? this.summary() : EMPTY_CART);

  readonly restoring = this.session.restoring;
  readonly signedIn = computed(() => this.session.current() !== null);
  readonly canUseCart = computed(() => this.customer() !== null);
  readonly loading = computed(() => this.canUseCart() && (this.owner() !== this.customer()
    || (!this.ready() && !this.failure())));
  readonly pending = this.operation.asReadonly();
  readonly busy = computed(() => this.pending() !== null);
  readonly loadError = this.failure.asReadonly();
  readonly notice = computed(() => this.owner() === this.customer() ? this.feedback() : null);
  readonly lines = computed(() => this.current().items);
  readonly count = computed(() => this.current().itemCount);
  readonly total = computed(() => this.current().total);
  readonly activeOrderId = computed(() => this.current().activeOrderId ?? null);

  constructor() {
    effect(() => {
      const customer = this.customer();
      untracked(() => {
        this.owner.set(customer);
        this.summary.set(EMPTY_CART);
        this.ready.set(false);
        this.failure.set('');
        this.feedback.set(null);
        this.operation.set(null);
        if (customer) void this.refresh();
      });
    });
  }

  lineFor(productId: number): CartLine | undefined {
    return this.lines().find(line => line.productId === productId);
  }

  quantityOf(productId: number): number {
    return this.lineFor(productId)?.quantity ?? 0;
  }

  async refresh() {
    const customer = this.customer();
    if (!customer || customer !== this.owner() || this.busy()) return;
    this.operation.set({ kind: 'refresh' });
    this.failure.set('');
    try {
      await this.load(customer);
    } catch (error) {
      if (this.isCurrent(customer) && !this.revokeOnUnauthorized(error)) {
        this.failure.set(toApiProblem(error).message);
      }
    } finally {
      if (this.isCurrent(customer)) this.operation.set(null);
    }
  }

  add(productId: number, quantity = 1) {
    return this.change({ kind: 'add', productId }, async (options, customer) => {
      const cart = await this.send(this.http.post<CartSummary>(`${CART_URL}/items`, { productId, quantity }, options));
      if (this.isCurrent(customer)) {
        this.summary.set(cart);
        this.feedback.set({ kind: 'added', message: 'Agregado a tu carrito.' });
      }
    });
  }

  setQuantity(productId: number, quantity: number) {
    return this.change({ kind: 'quantity', productId }, async (options, customer) => {
      const cart = await this.send(this.http.put<CartSummary>(`${CART_URL}/items/${productId}`, { quantity }, options));
      if (this.isCurrent(customer)) this.summary.set(cart);
    });
  }

  remove(productId: number) {
    return this.change({ kind: 'remove', productId }, async (options, customer) => {
      const cart = await this.send(this.http.delete<CartSummary>(`${CART_URL}/items/${productId}`, options));
      if (this.isCurrent(customer)) this.summary.set(cart);
    });
  }

  clear() {
    return this.change({ kind: 'clear' }, async (options, customer) => {
      for (const { productId } of this.lines()) {
        if (!this.isCurrent(customer)) return;
        const cart = await this.send(this.http.delete<CartSummary>(`${CART_URL}/items/${productId}`, options));
        if (this.isCurrent(customer)) this.summary.set(cart);
      }
    });
  }

  dismissNotice() {
    this.feedback.set(null);
  }

  private async change(operation: CartOperation, action: (options: { headers: HttpHeaders }, customer: LoginResponse) => Promise<void>) {
    const customer = this.customer();
    if (!customer || customer !== this.owner() || this.busy() || !this.ready() || this.failure()) return;
    this.operation.set(operation);
    this.feedback.set(null);
    try {
      await action(this.options(customer), customer);
    } catch (error) {
      if (!this.isCurrent(customer) || this.revokeOnUnauthorized(error)) return;
      const status = error instanceof HttpErrorResponse ? error.status : null;
      const message = status === 403 ? 'El carrito requiere una cuenta de cliente.' : toApiProblem(error).message;
      this.feedback.set({ kind: 'error', message });
      if (status === 404 || status === 409 || status === 0 || (status !== null && status >= 500) || error instanceof TimeoutError) {
        try {
          await this.load(customer);
        } catch (refreshError) {
          if (this.isCurrent(customer) && !this.revokeOnUnauthorized(refreshError)) {
            this.failure.set('No pudimos actualizar el carrito. Vuelve a consultarlo antes de reintentar.');
          }
        }
      }
    } finally {
      if (this.isCurrent(customer)) this.operation.set(null);
    }
  }

  private async load(customer: LoginResponse) {
    const cart = await this.send(this.http.get<CartSummary>(CART_URL, this.options(customer)));
    if (!this.isCurrent(customer)) return;
    this.summary.set(cart);
    this.ready.set(true);
    this.failure.set('');
  }

  private options(customer: LoginResponse) {
    return { headers: new HttpHeaders({ Authorization: `Bearer ${customer.accessToken}` }) };
  }

  private isCurrent(customer: LoginResponse) {
    return this.customer() === customer && this.owner() === customer;
  }

  private revokeOnUnauthorized(error: unknown) {
    if (!(error instanceof HttpErrorResponse) || error.status !== 401) return false;
    this.session.signOut();
    return true;
  }

  private send<T>(request: Observable<T>) {
    return firstValueFrom(request.pipe(timeout(10000)));
  }
}
