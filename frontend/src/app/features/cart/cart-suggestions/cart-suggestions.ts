import { afterRenderEffect, Component, computed, DestroyRef, ElementRef, inject, input, OnInit, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { Product } from '../../../core/api/product.model';
import { ProductService } from '../../../core/api/product.service';
import { SessionService } from '../../../core/auth/session.service';
import { CartService } from '../../../core/cart/cart.service';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { FallbackImageDirective } from '../../../shared/fallback-image.directive';
import { formatPrice } from '../../../shared/format-price';
import { prefersReducedMotion } from '../../../shared/motion';
import { normalizeText } from '../../home/home-selection';

const seenByCustomer = new Set<string>();
const LIMIT = 12;

function hasSeenSuggestions(key: string): boolean {
  try {
    return seenByCustomer.has(key) || localStorage.getItem(key) === '1';
  } catch {
    return seenByCustomer.has(key);
  }
}

@Component({
  selector: 'app-cart-suggestions',
  imports: [RouterLink, DumboLoader, FallbackImageDirective],
  templateUrl: './cart-suggestions.html',
  styleUrl: './cart-suggestions.scss',
  host: { '(window:resize)': 'updateCarousel()' },
})
export class CartSuggestions implements OnInit {
  private readonly productService = inject(ProductService);
  private readonly session = inject(SessionService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly track = viewChild.required<ElementRef<HTMLUListElement>>('track');
  private readonly products = signal<Product[]>([]);
  private readonly storageKey = computed(() => {
    const account = this.session.current()?.account;
    return account?.role === 'Client' ? `dumbo.cart.suggestions:${account.id}` : null;
  });
  private trigger: HTMLButtonElement | null = null;
  private readonly snapshot = signal<Product[] | null>(null);

  readonly returnFocus = input.required<HTMLElement>();
  protected readonly cart = inject(CartService);
  protected readonly fetching = signal(true);
  protected readonly cartIds = computed(() => new Set(this.cart.lines().map(line => line.productId)));
  protected readonly recommendations = computed(() => {
    const products = this.products();
    const cartIds = this.cartIds();
    const categoriesInCart = new Set(products.filter(p => cartIds.has(p.id)).map(p => normalizeText(p.category)));
    const rank = (p: Product) => Number(categoriesInCart.has(normalizeText(p.category)));
    return products.filter(p => p.stock > 0 && Number.isFinite(p.price) && p.price > 0 && !cartIds.has(p.id))
      .sort((a, b) => rank(a) - rank(b) || a.price - b.price || a.id - b.id)
      .slice(0, LIMIT);
  });
  protected readonly items = computed(() => this.snapshot() ?? this.recommendations());
  protected readonly isOpen = signal(false);
  protected readonly canScrollBack = signal(false);
  protected readonly canScrollForward = signal(false);
  protected readonly feedback = signal('');
  protected readonly addedSomething = computed(() => this.items().some(product => this.cartIds().has(product.id)));
  protected readonly formatPrice = formatPrice;

  constructor() {
    afterRenderEffect({
      write: () => {
        const key = this.storageKey();
        if (key && !hasSeenSuggestions(key)) this.open();
      },
      read: () => this.updateCarousel(),
    });
  }

  ngOnInit() {
    this.productService.getProducts().pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.fetching.set(false)),
    ).subscribe({
      next: products => this.products.set(products ?? []),
      error: () => this.products.set([]),
    });
  }

  protected open(trigger?: HTMLButtonElement) {
    const key = this.storageKey();
    const dialog = this.dialog().nativeElement;
    const recommendations = this.recommendations();
    if (!key || !dialog.isConnected || dialog.open || this.cart.busy() || !recommendations.length) return;

    this.trigger = trigger ?? null;
    this.feedback.set('');
    this.snapshot.set(recommendations);
    dialog.showModal();
    this.track().nativeElement.scrollLeft = 0;
    this.isOpen.set(true);
    seenByCustomer.add(key);
    try {
      localStorage.setItem(key, '1');
    } catch {
      // Conserva la decisión mientras la tienda siga abierta si el navegador bloquea el almacenamiento.
    }
  }

  protected dismiss() {
    this.dialog().nativeElement.close();
  }

  protected onClose() {
    if (this.dialog().nativeElement.open) return;
    this.isOpen.set(false);
    this.snapshot.set(null);
    const target = this.trigger?.isConnected ? this.trigger : this.returnFocus();
    target.focus({ preventScroll: true });
    this.trigger = null;
  }

  protected async add(product: Product) {
    if (this.cart.busy() || this.cartIds().has(product.id)) return;
    const dialog = this.dialog().nativeElement;
    this.feedback.set('');
    await this.cart.add(product.id);
    if (!dialog.isConnected || !dialog.open) return;
    const notice = this.cart.notice();
    if (!notice) return;
    this.feedback.set(notice.kind === 'added' ? `Agregaste ${product.name} al carrito.` : notice.message);
    this.cart.dismissNotice();
  }

  protected adding(productId: number) {
    const pending = this.cart.pending();
    return pending?.kind === 'add' && pending.productId === productId;
  }

  protected updateCarousel() {
    if (!this.isOpen()) return;
    const { scrollLeft, clientWidth, scrollWidth } = this.track().nativeElement;
    this.canScrollBack.set(scrollLeft > 1);
    this.canScrollForward.set(scrollLeft + clientWidth < scrollWidth - 1);
  }

  protected move(direction: -1 | 1) {
    const track = this.track().nativeElement;
    const children = track.children as HTMLCollectionOf<HTMLElement>;
    const first = children.item(0);
    const second = children.item(1);
    if (!first || !second) return;
    track.scrollBy({ left: (second.offsetLeft - first.offsetLeft) * direction, behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
  }

  protected moveWithKeyboard(event: Event, direction: -1 | 1) {
    if (event.target !== this.track().nativeElement) return;
    event.preventDefault();
    this.move(direction);
  }
}
