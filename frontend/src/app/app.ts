import { DOCUMENT } from '@angular/common';
import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SessionService } from './core/auth/session.service';
import { CartService } from './core/cart/cart.service';
import { FavoritesService } from './core/favorites/favorites.service';
import { ProductQuickView } from './features/products/product-quick-view/product-quick-view';
import { Decor } from './shared/decor/decor';
import { prefersReducedMotion } from './shared/motion';

@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, Decor, ProductQuickView],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  private readonly document = inject(DOCUMENT);
  protected readonly cart = inject(CartService);
  protected readonly session = inject(SessionService);
  protected readonly favorites = inject(FavoritesService);

  scrollToTop(event: Event) {
    event.preventDefault();
    this.document.defaultView?.scrollTo({ top: 0, behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
  }
}
