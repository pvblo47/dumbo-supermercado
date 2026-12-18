import { Component, computed, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Product } from '../../../core/api/product.model';
import { CartService } from '../../../core/cart/cart.service';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { LOGIN_PATH } from '../../account/account-paths';

@Component({
  selector: 'app-add-to-cart',
  imports: [RouterLink, DumboLoader],
  templateUrl: './add-to-cart.html',
  styleUrl: './add-to-cart.scss',
  host: { '[class.large]': 'size() === "large"' },
})
export class AddToCart {
  private readonly cart = inject(CartService);
  private readonly router = inject(Router);

  readonly product = input.required<Pick<Product, 'id' | 'name' | 'stock'>>();
  readonly size = input<'small' | 'large'>('small');
  readonly editing = input(false);

  protected readonly loginPath = LOGIN_PATH;
  protected get returnPath() { return this.router.url; }

  protected readonly canUseCart = this.cart.canUseCart;
  protected readonly signedIn = this.cart.signedIn;
  protected readonly restoring = this.cart.restoring;
  protected readonly loadingCart = this.cart.loading;
  protected readonly loadError = this.cart.loadError;
  protected readonly disabled = computed(() => this.cart.busy() || this.cart.loading() || !!this.cart.loadError());
  protected readonly updating = computed(() => {
    const operation = this.cart.pending();
    return operation !== null && 'productId' in operation && operation.productId === this.product().id;
  });
  protected readonly quantity = computed(() => this.cart.quantityOf(this.product().id));
  protected readonly stock = computed(() => this.cart.lineFor(this.product().id)?.availableStock ?? this.product().stock);
  protected readonly atLimit = computed(() => this.quantity() >= this.stock());
  protected readonly reducedQuantity = computed(() => Math.min(this.quantity() - 1, this.stock()));
  protected readonly decreaseLabel = computed(() => {
    if (this.reducedQuantity() === 0) return `Quitar ${this.product().name} del carrito`;
    if (this.reducedQuantity() < this.quantity() - 1) return `Ajustar a ${this.reducedQuantity()} unidades`;
    return 'Quitar una unidad';
  });

  protected increase() {
    const id = this.product().id;
    if (this.editing()) void this.cart.setQuantity(id, this.quantity() + 1);
    else void this.cart.add(id);
  }

  protected decrease() {
    const id = this.product().id;
    const quantity = this.reducedQuantity();
    if (quantity === 0) void this.cart.remove(id);
    else void this.cart.setQuantity(id, quantity);
  }
}
