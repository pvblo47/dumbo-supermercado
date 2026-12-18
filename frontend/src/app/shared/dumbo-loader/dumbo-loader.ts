import { Component, input } from '@angular/core';

@Component({
  selector: 'app-dumbo-loader',
  host: {
    class: 'dumbo-loader',
    '[attr.data-size]': 'size()',
    '[attr.role]': 'label() ? "status" : null',
    '[attr.aria-hidden]': 'label() ? null : "true"',
  },
  template: `
    <span class="dumbo-loader-symbol" aria-hidden="true">
      <span class="dumbo-loader-rays">
        @for (ray of rays; track ray) { <span></span> }
      </span>
      <span class="dumbo-loader-letter">d</span>
    </span>
    @if (label()) { <span>{{ label() }}</span> }
  `,
})
export class DumboLoader {
  readonly size = input<'small' | 'inline' | 'page'>('small');
  readonly label = input('');
  protected readonly rays = [0, 1, 2, 3, 4, 5, 6, 7];
}
