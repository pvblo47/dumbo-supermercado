import { ComponentFixture, fakeAsync, flushMicrotasks, TestBed, tick } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter, Router } from '@angular/router';
import { ProductList } from './product-list';
import { Product } from '../../../core/api/product.model';
import { QuickViewService } from '../product-quick-view/quick-view.service';
import { CatalogStateService } from '../catalog-state.service';
import { SessionService } from '../../../core/auth/session.service';

describe('ProductList: estados del catálogo', () => {
  let fixture: ComponentFixture<ProductList>;
  let http: HttpTestingController;
  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

  const products: Product[] = [
    { id: 1, sku: 'LAC-001', name: 'Leche entera', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1190, stock: 24, imageUrl: null },
    { id: 2, sku: 'DES-002', name: 'Huevos', category: 'Despensa', presentation: 'Caja 12 unidades', price: 3690, stock: 0, imageUrl: null },
  ];

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [ProductList], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ProductList);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('muestra la carga mientras espera la respuesta', () => {
    expect(text()).toContain('Cargando productos');
    http.expectOne('/api/products').flush([]);
  });

  it('muestra los productos con precio en CLP y disponibilidad', () => {
    http.expectOne('/api/products').flush(products);
    fixture.detectChanges();
    const cards = fixture.nativeElement.querySelectorAll('li.card');
    expect(cards.length).toBe(2);
    expect(text()).toContain('Leche entera');
    expect(text()).toContain('$1.190');
    expect(text()).toContain('Disponible');
    expect(text()).toContain('Sin stock');
  });

  it('muestra el estado vacío cuando la API no devuelve productos', () => {
    http.expectOne('/api/products').flush([]);
    fixture.detectChanges();
    expect(text()).toContain('Aún no hay productos');
  });

  it('muestra el error y permite reintentar', () => {
    http.expectOne('/api/products').flush(null, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();
    expect(text()).toContain('No pudimos cargar los productos');

    const retry: HTMLButtonElement = fixture.nativeElement.querySelector('.message.error button');
    retry.click();
    fixture.detectChanges();
    expect(text()).toContain('Cargando productos');

    http.expectOne('/api/products').flush(products);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('li.card').length).toBe(2);
  });

  describe('vista rápida', () => {
    it('cada tarjeta tiene un botón con texto oculto que abre la vista rápida con ese producto', () => {
      http.expectOne('/api/products').flush(products);
      fixture.detectChanges();
      const quick = TestBed.inject(QuickViewService);
      const open = spyOn(quick, 'open');
      const buttons = Array.from(fixture.nativeElement.querySelectorAll('li.card .hit')) as HTMLButtonElement[];
      expect(buttons.length).toBe(2);
      expect(buttons[1].textContent).toContain('Ver detalle de Huevos');
      expect(buttons[1].querySelector('.sr-only')).not.toBeNull();
      buttons[1].click();
      const [product, trigger, tone] = open.calls.mostRecent().args;
      expect(product.sku).toBe('DES-002');
      expect(trigger).toBe(buttons[1]);
      expect(tone).toBe(1);
    });

    it('muestra la categoría como pill con el tono de su rotación', () => {
      http.expectOne('/api/products').flush(products);
      fixture.detectChanges();
      const pills = Array.from(fixture.nativeElement.querySelectorAll('li.card .pill')) as HTMLElement[];
      expect(pills.map(pill => pill.textContent!.trim())).toEqual(['Lácteos', 'Despensa']);
      expect(pills[0].style.getPropertyValue('--tone-bg')).not.toBe(pills[1].style.getPropertyValue('--tone-bg'));
    });
  });

  describe('chips de categoría', () => {
    const catalog: Product[] = [
      ...products,
      { id: 3, sku: 'PAN-003', name: 'Marraqueta', category: 'Panadería', presentation: 'Kilo', price: 2100, stock: 10, imageUrl: null },
      { id: 4, sku: 'PAN-004', name: 'Hallulla', category: 'Panadería', presentation: 'Kilo', price: 2200, stock: 10, imageUrl: null },
    ];
    const chips = () => Array.from(fixture.nativeElement.querySelectorAll('.chip')) as HTMLAnchorElement[];

    it('muestra Todos y las categorías reales en orden de aparición con su cantidad', () => {
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      expect(chips().map(c => c.textContent!.trim())).toEqual(['Todos', 'Lácteos (1)', 'Despensa (1)', 'Panadería (2)']);
      expect(fixture.nativeElement.querySelector('.kicker').textContent).toContain('CATÁLOGO');
    });

    it('enlaza cada chip al filtro correspondiente', () => {
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      const hrefs = chips().map(c => decodeURIComponent(c.getAttribute('href')!));
      expect(hrefs).toEqual(['/catalogo', '/catalogo?categoria=Lácteos', '/catalogo?categoria=Despensa', '/catalogo?categoria=Panadería']);
    });

    it('marca como activo el chip de la categoría de la URL', async () => {
      await TestBed.inject(Router).navigate([], { queryParams: { categoria: 'panaderia' } });
      fixture.detectChanges();
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      const active = chips().filter(c => c.classList.contains('active'));
      expect(active.length).toBe(1);
      expect(active[0].textContent).toContain('Panadería (2)');
      expect(active[0].getAttribute('aria-current')).toBe('true');
    });

    it('marca Todos cuando no hay filtro', () => {
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      expect(chips()[0].classList.contains('active')).toBeTrue();
    });
  });

  describe('filtro por categoría', () => {
    const catalog: Product[] = [
      ...products,
      { id: 3, sku: 'PAN-003', name: 'Marraqueta', category: 'Panadería', presentation: 'Kilo', price: 2100, stock: 10, imageUrl: null },
      { id: 4, sku: 'PAN-004', name: 'Hallulla', category: 'Panadería', presentation: 'Kilo', price: 2200, stock: 10, imageUrl: null },
    ];
    const go = async (categoria: string | null) => {
      await TestBed.inject(Router).navigate([], { queryParams: { categoria } });
      fixture.detectChanges();
    };

    it('filtra por la categoría de la URL sin distinguir mayúsculas ni tildes', async () => {
      await go('panaderia');
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelectorAll('li.card').length).toBe(2);
      expect(fixture.nativeElement.querySelector('h1').textContent).toContain('Panadería');
      expect(text()).toContain('2 productos en Panadería');
    });

    it('muestra un estado vacío si la categoría no tiene productos', async () => {
      await go('Carnes');
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      expect(text()).toContain('No hay productos en esta categoría');
      expect(fixture.nativeElement.querySelector('.message a')).not.toBeNull();
    });

    it('reacciona a cambios del parámetro y vuelve a todos los productos', async () => {
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelectorAll('li.card').length).toBe(4);
      expect(text()).toContain('4 productos en el catálogo');

      await go('Despensa');
      expect(fixture.nativeElement.querySelectorAll('li.card').length).toBe(1);
      expect(text()).toContain('1 producto en Despensa');

      await go(null);
      expect(fixture.nativeElement.querySelectorAll('li.card').length).toBe(4);
      expect(fixture.nativeElement.querySelector('.chip.active').textContent).toContain('Todos');
    });
  });

  describe('filtros', () => {
    const catalog: Product[] = [
      ...products,
      { id: 3, sku: 'PAN-003', name: 'Marraqueta', category: 'Panadería', presentation: 'Kilo', price: 2100, stock: 10, imageUrl: null },
      { id: 4, sku: 'LAC-004', name: 'Leche descremada', category: 'Lácteos', presentation: 'Caja 1 litro', price: 1290, stock: 0, imageUrl: null },
    ];
    const names = () => (Array.from(fixture.nativeElement.querySelectorAll('li.card h2')) as HTMLElement[]).map(h => h.textContent!.trim());
    const go = async (queryParams: Record<string, string | null>) => {
      await TestBed.inject(Router).navigate([], { queryParams });
      fixture.detectChanges();
    };
    const load = () => {
      http.expectOne('/api/products').flush(catalog);
      fixture.detectChanges();
    };

    it('no muestra la barra mientras no hay productos', () => {
      http.expectOne('/api/products').flush([]);
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('.toolbar')).toBeNull();
    });

    it('busca por texto desde la URL y muestra cuántos coinciden', async () => {
      await go({ q: 'leche' });
      load();
      expect(names()).toEqual(['Leche entera', 'Leche descremada']);
      expect(text()).toContain('2 de 4 productos en el catálogo');
      expect((fixture.nativeElement.querySelector('.search input') as HTMLInputElement).value).toBe('leche');
    });

    it('combina categoría, stock y orden', async () => {
      await go({ categoria: 'Lácteos', stock: '1' });
      load();
      expect(names()).toEqual(['Leche entera']);
      await go({ orden: 'precio-desc' });
      expect(names()).toEqual(['Huevos', 'Marraqueta', 'Leche descremada', 'Leche entera']);
    });

    it('filtra por rango de precio', async () => {
      await go({ min: '1200', max: '2500' });
      load();
      expect(names()).toEqual(['Marraqueta', 'Leche descremada']);
    });

    it('lleva los cambios de la barra a la URL conservando la categoría', async () => {
      await go({ categoria: 'Lácteos' });
      load();
      const router = TestBed.inject(Router);
      const navigate = spyOn(router, 'navigate').and.callThrough();
      const stock = fixture.nativeElement.querySelector('.switch input') as HTMLInputElement;
      stock.click();
      const [, extras] = navigate.calls.mostRecent().args;
      expect(extras!.queryParams).toEqual(jasmine.objectContaining({ stock: '1' }));
      expect(extras!.queryParamsHandling).toBe('merge');
      await fixture.whenStable();
      fixture.detectChanges();
      expect(router.url).toContain('categoria=');
      expect(names()).toEqual(['Leche entera']);
    });

    it('espera a que se deje de escribir antes de buscar', fakeAsync(() => {
      load();
      const router = TestBed.inject(Router);
      const navigate = spyOn(router, 'navigate').and.resolveTo(true);
      const input = fixture.nativeElement.querySelector('.search input') as HTMLInputElement;
      input.value = 'mar';
      input.dispatchEvent(new Event('input'));
      tick(100);
      expect(navigate).not.toHaveBeenCalled();
      tick(200);
      expect(navigate.calls.mostRecent().args[1]!.queryParams).toEqual(jasmine.objectContaining({ q: 'mar' }));
    }));

    it('muestra un estado vacío propio y permite limpiar los filtros', async () => {
      await go({ q: 'chocolate', stock: '1' });
      load();
      expect(text()).toContain('Ningún producto coincide con los filtros');
      expect(fixture.nativeElement.querySelector('.badge').textContent.trim()).toBe('2');
      (fixture.nativeElement.querySelector('.message button') as HTMLButtonElement).click();
      await fixture.whenStable();
      fixture.detectChanges();
      expect(names().length).toBe(4);
      expect(fixture.nativeElement.querySelector('.clear')).toBeNull();
    });

    it('los chips de categoría conservan los demás filtros', async () => {
      await go({ q: 'leche' });
      load();
      const chip = fixture.nativeElement.querySelectorAll('.chip')[1] as HTMLAnchorElement;
      const href = decodeURIComponent(chip.getAttribute('href')!);
      expect(href).toContain('q=leche');
      expect(href).toContain('categoria=Lácteos');
    });
  });

  describe('mejoras del listado', () => {
    const many: Product[] = Array.from({ length: 30 }, (_, i) => ({
      id: i + 1, sku: `SKU-${i + 1}`, name: `Producto ${i + 1}`, category: i % 2 ? 'Lácteos' : 'Despensa',
      presentation: 'Unidad', price: 1000 + i * 10, stock: 5, imageUrl: null,
    }));
    const cards = () => fixture.nativeElement.querySelectorAll('li.card').length;
    const go = async (queryParams: Record<string, string | null>) => {
      await TestBed.inject(Router).navigate([], { queryParams });
      fixture.detectChanges();
    };

    beforeEach(() => localStorage.removeItem('dumbo.carrito'));
    afterEach(() => localStorage.removeItem('dumbo.carrito'));

    it('muestra 12 productos y carga más de a 12', () => {
      http.expectOne('/api/products').flush(many);
      fixture.detectChanges();
      expect(cards()).toBe(12);
      expect(text()).toContain('Mostrando 12 de 30');
      const more = () => fixture.nativeElement.querySelector('.load-more') as HTMLButtonElement | null;
      more()!.click();
      fixture.detectChanges();
      expect(cards()).toBe(24);
      expect(fixture.nativeElement.querySelectorAll('.card.appended.is-visible').length).toBe(12);
      expect(more()!.textContent).toContain('Cargar 6 más');
      more()!.click();
      fixture.detectChanges();
      expect(cards()).toBe(30);
      expect(text()).toContain('Mostrando 30 de 30');
      expect(more()).toBeNull();
    });

    it('vuelve a la primera página al cambiar los filtros', async () => {
      http.expectOne('/api/products').flush(many);
      fixture.detectChanges();
      (fixture.nativeElement.querySelector('.load-more') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(cards()).toBe(24);
      await go({ orden: 'precio-desc' });
      expect(cards()).toBe(12);
    });

    it('muestra chips de filtros activos que se quitan de a uno', async () => {
      await go({ q: 'producto', stock: '1', min: '1000' });
      http.expectOne('/api/products').flush(many);
      fixture.detectChanges();
      const chips = () => Array.from(fixture.nativeElement.querySelectorAll('.filter-chip')) as HTMLButtonElement[];
      expect(chips().map(c => c.textContent!.replace('Quitar filtro', '').trim())).toEqual(['“producto”', 'Desde $1.000', 'Solo con stock']);
      chips()[2].click();
      await fixture.whenStable();
      fixture.detectChanges();
      expect(TestBed.inject(Router).url).not.toContain('stock=');
      expect(chips().length).toBe(2);
    });

    it('permite que un cliente agregue al carrito sin abrir la vista rápida', fakeAsync(() => {
      const session = TestBed.inject(SessionService);
      session.login('cliente@example.test', 'Dumbo2026x').subscribe();
      http.expectOne('/api/auth/login').flush({
        accessToken: 'token-cliente', tokenType: 'Bearer',
        expiresAt: new Date(Date.now() + 60_000).toISOString(),
        account: { id: '1', email: 'cliente@example.test', firstName: 'Cliente', lastName: 'Demo', phone: '', role: 'Client', status: 'Active' },
      });

      http.expectOne('/api/products').flush(products);
      fixture.detectChanges();
      TestBed.tick();
      http.expectOne({ url: '/api/cart', method: 'GET' }).flush({ items: [], itemCount: 0, total: 0, currency: 'CLP' });
      flushMicrotasks();
      fixture.detectChanges();

      const open = spyOn(TestBed.inject(QuickViewService), 'open');
      (fixture.nativeElement.querySelector('li.card button.add') as HTMLButtonElement).click();
      const request = http.expectOne({ url: '/api/cart/items', method: 'POST' });
      expect(request.request.body).toEqual({ productId: 1, quantity: 1 });
      request.flush({
        items: [{ productId: 1, sku: 'LAC-001', name: 'Leche entera', presentation: 'Caja 1 litro',
          unitPrice: 1190, availableStock: 24, imageUrl: null, quantity: 1, lineTotal: 1190 }],
        itemCount: 1, total: 1190, currency: 'CLP',
      });
      flushMicrotasks();
      fixture.detectChanges();
      expect(open).not.toHaveBeenCalled();
      expect(fixture.nativeElement.querySelector('li.card .qty').textContent).toContain('1');
      expect((fixture.nativeElement.querySelectorAll('li.card .add')[0] as HTMLButtonElement).disabled).toBeTrue();
      session.signOut();
    }));

    describe('sugerencias de búsqueda', () => {
      const input = () => fixture.nativeElement.querySelector('.search input') as HTMLInputElement;
      const options = () => Array.from(fixture.nativeElement.querySelectorAll('.suggestions li')) as HTMLElement[];
      const type = (value: string) => {
        input().focus();
        input().value = value;
        input().dispatchEvent(new Event('input'));
        fixture.detectChanges();
      };
      const key = (k: string) => {
        input().dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
        fixture.detectChanges();
      };

      beforeEach(() => {
        http.expectOne('/api/products').flush(products);
        fixture.detectChanges();
      });

      it('sugiere productos desde dos letras', () => {
        type('l');
        expect(options().length).toBe(0);
        type('le');
        expect(options().map(o => o.querySelector('.suggestion-name')!.textContent)).toEqual(['Leche entera']);
        expect(input().getAttribute('aria-expanded')).toBe('true');
      });

      it('se recorre con las flechas y Enter abre la ficha', () => {
        const navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
        type('caja');
        expect(options().length).toBe(2);
        key('ArrowDown');
        key('ArrowDown');
        expect(input().getAttribute('aria-activedescendant')).toBe('suggestion-1');
        expect(options()[1].getAttribute('aria-selected')).toBe('true');
        (fixture.nativeElement.querySelector('form.toolbar') as HTMLFormElement).dispatchEvent(new Event('submit', { cancelable: true }));
        expect(navigate).toHaveBeenCalledWith(['/catalogo/producto', 2]);
      });

      it('Escape cierra la lista', () => {
        type('le');
        key('Escape');
        expect(input().getAttribute('aria-expanded')).toBe('false');
      });
    });
  });

  it('recuerda la búsqueda para volver desde la ficha', async () => {
    await TestBed.inject(Router).navigate([], { queryParams: { q: 'leche', orden: 'nombre' } });
    fixture.detectChanges();
    http.expectOne('/api/products').flush(products);
    expect(TestBed.inject(CatalogStateService).params()).toEqual({ q: 'leche', orden: 'nombre' });
  });
});
