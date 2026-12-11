import { Component, computed, DestroyRef, effect, inject, input, linkedSignal, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, convertToParamMap, Router, RouterLink } from '@angular/router';
import { describeError } from '../../../core/api/describe-error';
import { Product } from '../../../core/api/product.model';
import { ProductService } from '../../../core/api/product.service';
import { categoryTone } from '../../../shared/category-style';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { FallbackImageDirective } from '../../../shared/fallback-image.directive';
import { RevealDirective } from '../../../shared/reveal.directive';
import { AddToCart } from '../../cart/add-to-cart/add-to-cart';
import { FavoriteButton } from '../../favorites/favorite-button/favorite-button';
import { filterByCategory, normalizeText, summarizeCategories } from '../../home/home-selection';
import { CatalogStateService } from '../catalog-state.service';
import { QuickViewService } from '../product-quick-view/quick-view.service';
import {
  activeFilterCount, applyFilters, CatalogFilters, CatalogSort, EMPTY_FILTERS, filtersToParams, matchesQuery, parseFilters, priceBounds, SORT_OPTIONS,
} from '../catalog-filters';

type ListState = 'loading' | 'error' | 'empty' | 'ready';

/** Tantas tarjetas como esto llevan nombre de transición; más allá, el costo no compensa. */
const NAMED_CARDS = 48;
const SEARCH_DEBOUNCE_MS = 250;
export const PAGE_SIZE = 12;
const MAX_SUGGESTIONS = 6;

export interface ActiveFilterChip {
  id: string;
  label: string;
  reset: Partial<CatalogFilters>;
}

@Component({
  selector: 'app-product-list',
  imports: [RouterLink, Decor, DumboLoader, RevealDirective, AddToCart, FavoriteButton, FallbackImageDirective],
  templateUrl: './product-list.html',
  styleUrl: './product-list.scss',
})
export class ProductList implements OnInit {
  private readonly productService = inject(ProductService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly quickView = inject(QuickViewService);
  private readonly catalogState = inject(CatalogStateService);
  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly embeddedProducts = input<readonly Product[] | null>(null);
  readonly embedded = computed(() => this.embeddedProducts() !== null);
  private readonly routeParams = toSignal(this.route.queryParamMap, { initialValue: convertToParamMap({}) });
  private readonly params = computed(() => this.embedded() ? convertToParamMap(this.catalogState.homeParams()) : this.routeParams());
  private readonly fetchedProducts = signal<Product[]>([]);
  private readonly fetching = signal(true);

  readonly categoryParam = computed(() => this.params().get('categoria')?.trim() || null);
  readonly filters = computed(() => parseFilters(this.params()));
  readonly products = computed(() => this.embeddedProducts() ?? this.fetchedProducts());
  readonly loading = computed(() => !this.embedded() && this.fetching());
  readonly errorMessage = signal<string | null>(null);
  readonly categoryProducts = computed(() => {
    const category = this.categoryParam();
    return category ? filterByCategory(this.products(), category) : this.products();
  });
  readonly visibleProducts = computed(() => applyFilters(this.categoryProducts(), this.filters()));
  readonly activeFilters = computed(() => activeFilterCount(this.filters()));
  readonly bounds = computed(() => priceBounds(this.categoryProducts()));
  readonly sortOptions = SORT_OPTIONS;
  readonly filtersOpen = signal(false);

  readonly pageSize = PAGE_SIZE;
  readonly shown = linkedSignal({ source: () => [this.filters(), this.categoryParam()] as const, computation: () => PAGE_SIZE });
  readonly pagedProducts = computed(() => this.visibleProducts().slice(0, this.shown()));
  readonly remaining = computed(() => Math.max(0, this.visibleProducts().length - this.shown()));

  readonly filterChips = computed<ActiveFilterChip[]>(() => {
    const filters = this.filters();
    const chips: ActiveFilterChip[] = [];
    if (filters.query) chips.push({ id: 'q', label: `“${filters.query}”`, reset: { query: '' } });
    if (filters.minPrice !== null || filters.maxPrice !== null) {
      const label = filters.minPrice !== null && filters.maxPrice !== null
        ? `${formatPrice(filters.minPrice)} – ${formatPrice(filters.maxPrice)}`
        : filters.minPrice !== null ? `Desde ${formatPrice(filters.minPrice)}` : `Hasta ${formatPrice(filters.maxPrice!)}`;
      chips.push({ id: 'precio', label, reset: { minPrice: null, maxPrice: null } });
    }
    if (filters.inStock) chips.push({ id: 'stock', label: 'Solo con stock', reset: { inStock: false } });
    return chips;
  });

  readonly draft = linkedSignal(() => this.filters().query);
  readonly suggestOpen = signal(false);
  readonly activeSuggestion = signal(-1);
  readonly suggestions = computed(() => {
    const text = this.draft().trim();
    if (text.length < 2) return [];
    return this.categoryProducts().filter(product => matchesQuery(product, text)).slice(0, MAX_SUGGESTIONS);
  });
  readonly showSuggestions = computed(() => this.suggestOpen() && this.suggestions().length > 0);
  /** Nombre de la categoría tal como viene en los productos; si no hay, el de la URL. */
  readonly categoryName = computed(() => {
    const category = this.categoryParam();
    if (!category) return null;
    return this.categoryProducts()[0]?.category ?? category;
  });
  /** Categorías de los productos cargados, únicas y en el orden en que aparecen. */
  readonly categories = computed(() => summarizeCategories(this.products()));
  private readonly toneIndexes = computed(() => new Map(this.categories().map(category => [category.key, category.index])));
  readonly activeKey = computed(() => {
    const category = this.categoryParam();
    return category ? normalizeText(category) : null;
  });
  readonly state = computed<ListState>(() => {
    if (this.loading()) return 'loading';
    if (this.errorMessage()) return 'error';
    return this.visibleProducts().length ? 'ready' : 'empty';
  });
  readonly skeletons = Array.from({ length: 8 }, (_, i) => i);

  constructor() {
    this.destroyRef.onDestroy(() => this.clearSearchTimer());
    effect(() => {
      this.suggestions();
      this.activeSuggestion.set(-1);
    });
  }

  ngOnInit() {
    if (this.embedded()) return;
    this.route.queryParams.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => this.catalogState.remember(params));
    this.load();
  }

  load() {
    this.fetching.set(true);
    this.errorMessage.set(null);
    this.productService.getProducts().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: products => {
        this.fetchedProducts.set(products ?? []);
        this.fetching.set(false);
      },
      error: error => {
        this.fetchedProducts.set([]);
        this.errorMessage.set(describeError(error));
        this.fetching.set(false);
      },
    });
  }

  readonly formatPrice = formatPrice;
  readonly namedCards = NAMED_CARDS;

  toneIndex(product: Product) { return this.toneIndexes().get(normalizeText(product.category)) ?? 0; }
  toneBg(product: Product) { return categoryTone(this.toneIndex(product)).bg; }

  chooseHomeCategory(category: string | null) {
    this.catalogState.updateHome({ categoria: category });
  }

  updateFilters(changes: Partial<CatalogFilters>) {
    const queryParams = filtersToParams({ ...this.filters(), ...changes });
    if (this.embedded()) {
      this.catalogState.updateHome(queryParams);
    } else {
      this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge', replaceUrl: true });
    }
  }

  onSearch(value: string) {
    this.draft.set(value);
    this.suggestOpen.set(true);
    this.clearSearchTimer();
    this.searchTimer = setTimeout(() => this.updateFilters({ query: value }), SEARCH_DEBOUNCE_MS);
  }

  submitSearch(event: Event, value: string) {
    event.preventDefault();
    this.clearSearchTimer();
    const active = this.showSuggestions() ? this.suggestions()[this.activeSuggestion()] : undefined;
    this.suggestOpen.set(false);
    if (active) this.openSuggestion(active);
    else this.updateFilters({ query: value });
  }

  onSearchKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      if (this.showSuggestions()) event.stopPropagation();
      this.suggestOpen.set(false);
      return;
    }
    const count = this.suggestions().length;
    if (!count || (event.key !== 'ArrowDown' && event.key !== 'ArrowUp')) return;
    event.preventDefault();
    if (!this.suggestOpen()) {
      this.suggestOpen.set(true);
      return;
    }
    // -1 deja el foco en el texto escrito, sin sugerencia elegida.
    this.activeSuggestion.update(index => {
      const next = index + (event.key === 'ArrowDown' ? 1 : -1);
      if (next >= count) return -1;
      if (next < -1) return count - 1;
      return next;
    });
  }

  openSuggestion(product: Product) {
    this.suggestOpen.set(false);
    if (this.embedded()) this.catalogState.remember(this.catalogState.homeParams());
    this.router.navigate(['/catalogo/producto', product.id]);
  }

  closeSuggestions() {
    this.suggestOpen.set(false);
  }

  removeChip(chip: ActiveFilterChip) {
    this.updateFilters(chip.reset);
  }

  loadMore() {
    this.shown.update(count => count + PAGE_SIZE);
  }

  onSort(value: string) { this.updateFilters({ sort: value as CatalogSort }); }
  onStock(checked: boolean) { this.updateFilters({ inStock: checked }); }

  onPrice(edge: 'minPrice' | 'maxPrice', value: string) {
    const number = value.trim() === '' ? null : Number(value);
    this.updateFilters({ [edge]: number !== null && Number.isFinite(number) && number >= 0 ? Math.round(number) : null });
  }

  clearFilters() {
    this.clearSearchTimer();
    this.updateFilters({ ...EMPTY_FILTERS, sort: this.filters().sort });
  }

  private clearSearchTimer() {
    if (this.searchTimer !== null) clearTimeout(this.searchTimer);
    this.searchTimer = null;
  }

  openQuickView(product: Product, event: Event) {
    if (this.embedded()) this.catalogState.remember(this.catalogState.homeParams());
    this.quickView.open(product, event.currentTarget as HTMLElement, this.toneIndex(product));
  }
}
