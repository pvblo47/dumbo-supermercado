import { DestroyRef, Directive, ElementRef, effect, inject, input } from '@angular/core';
import { prefersReducedMotion } from '../../../shared/motion';

@Directive({
  selector: '[appCountUp]',
  host: { 'aria-hidden': 'true' },
})
export class CountUp {
  readonly appCountUp = input.required<number>();
  readonly duration = input(900);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private frame = 0;

  constructor() {
    inject(DestroyRef).onDestroy(() => cancelAnimationFrame(this.frame));
    effect(() => this.run(this.appCountUp()));
  }

  private run(target: number) {
    cancelAnimationFrame(this.frame);
    if (prefersReducedMotion() || target <= 0) {
      this.host.textContent = String(target);
      return;
    }
    const start = performance.now();
    const step = (now: number) => {
      const t = Math.min(1, (now - start) / this.duration());
      const eased = 1 - Math.pow(1 - t, 3);
      this.host.textContent = String(Math.round(target * eased));
      if (t < 1) this.frame = requestAnimationFrame(step);
    };
    this.host.textContent = '0';
    this.frame = requestAnimationFrame(step);
  }
}
