import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FallbackImageDirective } from './fallback-image.directive';

@Component({ imports: [FallbackImageDirective], template: '<div><img src="x" alt="Leche" appFallbackImage /></div>' })
class Host {}

describe('FallbackImageDirective', () => {
  it('muestra "Sin imagen" cuando la foto falla y lo quita si luego carga', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const img = el.querySelector('img')!;
    img.dispatchEvent(new Event('error'));
    expect(img.hidden).toBeTrue();
    expect(el.querySelector('.img-fallback')!.textContent).toBe('Sin imagen');
    img.dispatchEvent(new Event('error'));
    expect(el.querySelectorAll('.img-fallback').length).toBe(1);
    img.dispatchEvent(new Event('load'));
    expect(img.hidden).toBeFalse();
    expect(el.querySelector('.img-fallback')).toBeNull();
  });
});
