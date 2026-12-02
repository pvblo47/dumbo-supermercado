import { DOCUMENT } from '@angular/common';
import { Directive, ElementRef, HostListener, inject, OnDestroy } from '@angular/core';

// Si la foto no carga, la reemplaza por el mismo aviso "Sin imagen" de los productos sin foto.
@Directive({ selector: 'img[appFallbackImage]' })
export class FallbackImageDirective implements OnDestroy {
  private readonly img = inject<ElementRef<HTMLImageElement>>(ElementRef).nativeElement;
  private readonly doc = inject(DOCUMENT);
  private placeholder: HTMLElement | null = null;

  @HostListener('error')
  protected onError() {
    if (this.placeholder) return;
    this.img.hidden = true;
    this.placeholder = this.doc.createElement('span');
    this.placeholder.className = 'img-fallback';
    this.placeholder.textContent = 'Sin imagen';
    this.img.insertAdjacentElement('afterend', this.placeholder);
  }

  @HostListener('load')
  protected onLoad() {
    this.img.hidden = false;
    this.placeholder?.remove();
    this.placeholder = null;
  }

  ngOnDestroy() {
    this.placeholder?.remove();
  }
}
