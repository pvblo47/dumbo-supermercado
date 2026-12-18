import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SalesExclusions } from '../../../core/reports/report.model';
import { ReportsPage } from './reports-page';

describe('ReportsPage', () => {
  const none: SalesExclusions = { pedidos: 0, importe: 0, motivos: [], pedidosSinFecha: 0, importeSinFecha: 0 };

  function render(exclusiones: SalesExclusions) {
    TestBed.configureTestingModule({
      imports: [ReportsPage],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const fixture = TestBed.createComponent(ReportsPage);
    const empty = { corte: '2026-12-18T06:00:00Z', filasInvalidasDelCorte: 0, sinDatos: true, mensaje: 'Sin datos para el período seleccionado', datos: null };
    TestBed.inject(HttpTestingController).match(r => r.url.startsWith('/api/admin/reports/'))
      .forEach(req => req.flush(req.request.url.endsWith('/summary') ? { ...empty, exclusiones } : empty));
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;
    return { page: element.textContent!, notice: element.querySelector('.exclusions')?.textContent?.replace(/\s+/g, ' ') };
  }

  it('informa los pedidos excluidos aunque no queden ventas válidas', () => {
    const { page, notice } = render({
      pedidos: 3, importe: 1500, pedidosSinFecha: 1, importeSinFecha: 700,
      motivos: [{ motivo: 'TOTAL_DESCUADRADO', pedidos: 2 }, { motivo: 'PRECIO_CERO', pedidos: 1 }],
    });
    expect(page).toContain('Sin datos para el período seleccionado');
    expect(notice).toContain('3 pedidos pagados excluidos por $1.500');
    expect(notice).toContain('2 con un total que no cuadra, 1 con productos a precio cero');
    expect(notice).toContain('1 pedido pagado sin fecha de pago por $700');
  });

  it('no muestra el aviso cuando no hay exclusiones', () => expect(render(none).notice).toBeUndefined());
});
