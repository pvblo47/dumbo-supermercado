import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ProductService } from '../../core/api/product.service';
import { SessionService } from '../../core/auth/session.service';
import { ManagedAccountsService } from '../../core/staff/managed-accounts.service';
import { StaffRequest } from '../../core/staff/staff-request';
import { Overview } from './overview';

describe('Resumen de gestión', () => {
  function render(role: string, offline = false) {
    const list = jasmine.createSpy().and.returnValue(of({ total: 7 }));
    const getProducts = () => offline ? throwError(() => new Error()) :
      of([{ category: 'Panadería', stock: 0 }, { category: 'Panadería', stock: 3 }]);
    TestBed.configureTestingModule({
      imports: [Overview],
      providers: [
        provideRouter([]),
        { provide: SessionService, useValue: { current: () => ({ account: { role, firstName: 'Ana' } }) } },
        { provide: ManagedAccountsService, useValue: { list } },
        { provide: ProductService, useValue: { getProducts } },
        { provide: StaffRequest, useValue: {} },
      ],
    });
    const fixture = TestBed.createComponent(Overview);
    fixture.detectChanges();
    return { list, metrics: fixture.componentInstance['metrics'](), text: fixture.nativeElement.textContent };
  }

  it('agrupa productos y cuenta los agotados para administración', () => {
    const { metrics, text } = render('Admin');
    expect(metrics.map(m => m.value)).toEqual([7, 7, 2, 1]);
    expect(text).toContain('Panadería');
  });

  it('omite la consulta de trabajadores para el rol trabajador', () => {
    const { list, text } = render('Worker');
    expect(list.calls.allArgs().map(args => args[0])).toEqual(['clients']);
    expect(text).not.toContain('Trabajadores');
  });

  it('distingue un catálogo inaccesible de uno vacío', () => {
    expect(render('Admin', true).metrics.map(m => m.value)).toEqual([7, 7, null, null]);
  });
});
