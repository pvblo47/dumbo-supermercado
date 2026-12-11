import { DOCUMENT } from '@angular/common';
import { computed, Directive, ElementRef, HostListener, inject, input, OnChanges, OnDestroy, signal } from '@angular/core';

// Si la foto no carga, la reemplaza por el mismo aviso "Sin imagen" de los productos sin foto.
@Directive({
  selector: 'img[appFallbackImage]',
  exportAs: 'appFallbackImage',
  host: { '[attr.src]': 'source() || null', '[class.photo-pending]': 'pending()' },
})
export class FallbackImageDirective implements OnChanges, OnDestroy {
  private readonly img = inject<ElementRef<HTMLImageElement>>(ElementRef).nativeElement;
  private readonly doc = inject(DOCUMENT);
  private placeholder: HTMLElement | null = null;
  private readonly settled = signal(false);
  readonly source = input('', { alias: 'src' });
  readonly pending = computed(() => !!this.source() && !this.settled());

  ngOnChanges() {
    this.settled.set(false);
    this.clearFallback();
  }

  @HostListener('error')
  protected onError() {
    this.settled.set(true);
    if (this.placeholder) return;
    this.img.hidden = true;
    this.placeholder = this.doc.createElement('span');
    this.placeholder.className = 'img-fallback';
    this.placeholder.textContent = 'Sin imagen';
    this.img.insertAdjacentElement('afterend', this.placeholder);
  }

  @HostListener('load')
  protected onLoad() {
    this.settled.set(true);
    this.clearFallback();
  }

  private clearFallback() {
    this.img.hidden = false;
    this.placeholder?.remove();
    this.placeholder = null;
  }

  ngOnDestroy() {
    this.placeholder?.remove();
  }
}
