import { DestroyRef, Directive, ElementRef, effect, inject, input } from '@angular/core';
import { prefersReducedMotion } from '../../../shared/motion';

@Directive({
  selector: '[appCountUp]',
  host: { 'aria-hidden': 'true' },
})
export class CountUp {
  readonly appCountUp = input.required<number>();
  readonly duration = input(900);
  readonly format = input<(value: number) => string>(value => String(Math.round(value)));

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private frame = 0;

  constructor() {
    inject(DestroyRef).onDestroy(() => cancelAnimationFrame(this.frame));
    effect(() => this.run(this.appCountUp()));
  }

  private run(target: number) {
    cancelAnimationFrame(this.frame);
    if (prefersReducedMotion() || target <= 0) {
      this.host.textContent = this.format()(target);
      return;
    }
    const start = performance.now();
    const step = (now: number) => {
      const t = Math.min(1, (now - start) / this.duration());
      const eased = 1 - Math.pow(1 - t, 3);
      this.host.textContent = this.format()(target * eased);
      if (t < 1) this.frame = requestAnimationFrame(step);
    };
    this.host.textContent = this.format()(0);
    this.frame = requestAnimationFrame(step);
  }
}
