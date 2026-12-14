import { AfterViewInit, DestroyRef, Directive, ElementRef, Renderer2, inject } from '@angular/core';

@Directive({
  selector: '[appSlidingChips]',
  host: { class: 'sliding' },
})
export class SlidingChips implements AfterViewInit {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly renderer = inject(Renderer2);
  private readonly destroyRef = inject(DestroyRef);
  private pill?: HTMLElement;

  ngAfterViewInit() {
    this.pill = this.renderer.createElement('span');
    this.renderer.addClass(this.pill, 'chip-pill');
    this.renderer.addClass(this.pill, 'instant');
    this.renderer.setAttribute(this.pill, 'aria-hidden', 'true');
    this.renderer.insertBefore(this.host, this.pill, this.host.firstChild);
    this.place();
    requestAnimationFrame(() => this.pill?.classList.remove('instant'));

    const mutations = new MutationObserver(() => this.place());
    mutations.observe(this.host, { subtree: true, childList: true, attributes: true, attributeFilter: ['class'] });
    const resize = new ResizeObserver(() => {
      this.pill?.classList.add('instant');
      this.place();
      requestAnimationFrame(() => this.pill?.classList.remove('instant'));
    });
    resize.observe(this.host);
    this.destroyRef.onDestroy(() => {
      mutations.disconnect();
      resize.disconnect();
    });
  }

  private place() {
    const pill = this.pill;
    if (!pill) return;
    const active = this.host.querySelector<HTMLElement>('.chip.on');
    if (!active) {
      pill.style.opacity = '0';
      return;
    }
    pill.style.opacity = '1';
    pill.style.width = `${active.offsetWidth}px`;
    pill.style.height = `${active.offsetHeight}px`;
    pill.style.transform = `translate(${active.offsetLeft}px, ${active.offsetTop}px)`;
  }
}
