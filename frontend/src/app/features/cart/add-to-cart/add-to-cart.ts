import { Component, computed, inject, input } from '@angular/core';
import { Product } from '../../../core/api/product.model';
import { CartService } from '../../../core/cart/cart.service';

@Component({
  selector: 'app-add-to-cart',
  templateUrl: './add-to-cart.html',
  styleUrl: './add-to-cart.scss',
  host: { '[class.large]': 'size() === "large"' },
})
export class AddToCart {
  private readonly cart = inject(CartService);

  readonly product = input.required<Product>();
  readonly size = input<'small' | 'large'>('small');

  readonly quantity = computed(() => this.cart.quantityOf(this.product().id));
  readonly available = computed(() => this.product().stock > 0);
  readonly atLimit = computed(() => this.quantity() >= this.product().stock);

  add() { this.cart.add(this.product()); }
  increase() { this.cart.add(this.product()); }
  decrease() { this.cart.setQuantity(this.product(), this.quantity() - 1); }
}
