import { Component, DestroyRef, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { ProductService } from '../../core/api/product.service';
import { CategorySummary, summarizeCategories } from '../../features/home/home-selection';
import { CategoryIcon } from '../category-icon/category-icon';
import { categoryTone } from '../category-style';
import { DumboLoader } from '../dumbo-loader/dumbo-loader';

@Component({
  selector: 'app-store-navigation',
  imports: [RouterLink, RouterLinkActive, CategoryIcon, DumboLoader],
  templateUrl: './store-navigation.html',
  styleUrl: './store-navigation.scss',
  host: {
    '(document:click)': 'closeOutside($event.target)',
    '(focusout)': 'closeOutside($event.relatedTarget)',
    '(keydown.escape)': 'closeWithKeyboard($event)',
  },
})
export class StoreNavigation {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly products = inject(ProductService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('categoryTrigger');
  protected readonly open = signal(false);
  protected readonly categories = signal<CategorySummary[] | null>(null);
  protected readonly loading = signal(false);
  protected readonly categoryTone = categoryTone;

  constructor() {
    inject(Router).events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationStart) this.open.set(false);
    });
  }

  protected toggle() {
    this.open.update(open => !open);
    if (!this.open() || this.categories() || this.loading()) return;
    this.loading.set(true);
    this.products.getProducts().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: products => {
        this.categories.set(summarizeCategories(products));
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  protected closeOutside(target: EventTarget | null) {
    if (this.open() && !(target instanceof Node && this.host.nativeElement.contains(target))) this.open.set(false);
  }

  protected closeWithKeyboard(event: Event) {
    if (!this.open()) return;
    event.preventDefault();
    this.open.set(false);
    this.trigger().nativeElement.focus();
  }
}
