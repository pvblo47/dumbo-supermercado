import { Component, input } from '@angular/core';

@Component({
  selector: 'app-checkout-steps',
  template: `
    <ol class="steps" aria-label="Etapas de compra">
      @for (step of steps; track step; let index = $index) {
        <li [class.reached]="index <= active()" [attr.aria-current]="index === active() ? 'step' : null">
          <span aria-hidden="true">{{ index + 1 }}</span>
          {{ index === 2 ? finalLabel() : step }}
        </li>
      }
    </ol>
  `,
  styleUrl: './checkout-steps.scss',
})
export class CheckoutSteps {
  readonly active = input.required<0 | 1 | 2>();
  readonly finalLabel = input('Confirmación');
  protected readonly steps = ['Carrito', 'Datos y pago', 'Confirmación'];
}
