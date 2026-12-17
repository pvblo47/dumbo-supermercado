import { DOCUMENT } from '@angular/common';
import { Component, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, of, switchMap, timer } from 'rxjs';
import { SessionService } from './core/auth/session.service';
import { CartService } from './core/cart/cart.service';
import { FavoritesService } from './core/favorites/favorites.service';
import { ProductQuickView } from './features/products/product-quick-view/product-quick-view';
import { Decor } from './shared/decor/decor';
import { DumboLoader } from './shared/dumbo-loader/dumbo-loader';
import { StaffMenu } from './shared/staff-menu/staff-menu';
import { prefersReducedMotion } from './shared/motion';
import { StoreNavigation } from './shared/store-navigation/store-navigation';

const MANAGEMENT_URL = /^\/(?:gestion|admin)(?:[/?#]|$)/;

@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, Decor, DumboLoader, ProductQuickView, StaffMenu, StoreNavigation],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  private readonly document = inject(DOCUMENT);
  private readonly router = inject(Router);
  protected readonly management = toSignal(this.router.events.pipe(
    filter(event => event instanceof NavigationEnd),
    map(event => MANAGEMENT_URL.test(event.urlAfterRedirects)),
  ), { initialValue: MANAGEMENT_URL.test(this.router.url) });
  protected readonly cart = inject(CartService);
  protected readonly session = inject(SessionService);
  protected readonly favorites = inject(FavoritesService);
  protected readonly pageLoading = toSignal(toObservable(inject(Router).currentNavigation).pipe(
    switchMap(current => current ? timer(150).pipe(map(() => true)) : of(false)),
  ), { initialValue: false });

  scrollToTop(event: Event) {
    event.preventDefault();
    this.document.defaultView?.scrollTo({ top: 0, behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
  }
}
