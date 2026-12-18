import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CartService } from '../../../core/cart/cart.service';
import { Decor } from '../../../shared/decor/decor';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { FallbackImageDirective } from '../../../shared/fallback-image.directive';
import { AddToCart } from '../add-to-cart/add-to-cart';
import { CartSuggestions } from '../cart-suggestions/cart-suggestions';
import { CheckoutSteps } from '../checkout-steps/checkout-steps';

@Component({
  selector: 'app-cart-page',
  imports: [RouterLink, Decor, DumboLoader, AddToCart, CartSuggestions, FallbackImageDirective, CheckoutSteps],
  templateUrl: './cart-page.html',
  styleUrl: './cart-page.scss',
})
export class CartPage {
  protected readonly cart = inject(CartService);
  protected readonly formatPrice = (amount: number) => formatPrice(amount, true);

  constructor() {
    void this.cart.refresh();
  }
}
