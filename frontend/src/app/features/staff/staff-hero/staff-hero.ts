import { Component, input } from '@angular/core';
import { Decor } from '../../../shared/decor/decor';

export type StaffHeroStyle = 'leaves' | 'band';

@Component({
  selector: 'app-staff-hero',
  imports: [Decor],
  templateUrl: './staff-hero.html',
  styleUrl: './staff-hero.scss',
  host: { '[attr.data-style]': 'look()' },
})
export class StaffHero {
  readonly kicker = input.required<string>();
  readonly title = input.required<string>();
  readonly highlight = input('');
  readonly lead = input('');
  readonly look = input<StaffHeroStyle>('leaves');
}
