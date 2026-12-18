import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { ProductService } from '../../../core/api/product.service';
import { FavoritesService } from '../../../core/favorites/favorites.service';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { FallbackImageDirective } from '../../../shared/fallback-image.directive';
import { formatPrice } from '../../../shared/format-price';
import { AddToCart } from '../../cart/add-to-cart/add-to-cart';

@Component({
  selector: 'app-favorites-page',
  imports: [RouterLink, Decor, DumboLoader, AddToCart, FallbackImageDirective],
  templateUrl: './favorites-page.html',
  styleUrl: './favorites-page.scss',
})
export class FavoritesPage implements OnInit {
  protected readonly favorites = inject(FavoritesService);
  private readonly products = inject(ProductService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly formatPrice = formatPrice;
  protected readonly refreshing = signal(false);

  ngOnInit() {
    if (!this.favorites.count()) return;
    this.refreshing.set(true);
    // Si la API no responde se muestran los datos guardados.
    this.products.getProducts().pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.refreshing.set(false)),
    ).subscribe({
      next: catalog => this.favorites.refresh(catalog),
      error: () => undefined,
    });
  }
}
