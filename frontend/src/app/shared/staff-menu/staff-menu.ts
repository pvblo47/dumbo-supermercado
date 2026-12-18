import { Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { AccountRole } from '../../core/auth/account.model';
import { SessionService } from '../../core/auth/session.service';

interface StaffLink {
  path: string;
  label: string;
  detail: string;
  roles: AccountRole[];
}

export const LINKS: StaffLink[] = [
  { path: '/gestion', label: 'Resumen', detail: 'Panel de gestión', roles: ['Worker', 'Admin'] },
  { path: '/gestion/clientes', label: 'Clientes', detail: 'Registrar, editar y habilitar cuentas', roles: ['Worker', 'Admin'] },
  { path: '/gestion/trabajadores', label: 'Trabajadores', detail: 'Cuentas del personal', roles: ['Admin'] },
  { path: '/gestion/productos/nuevo', label: 'Nuevo producto', detail: 'Alta manual en el catálogo', roles: ['Worker', 'Admin'] },
  { path: '/gestion/productos/carga-masiva', label: 'Carga masiva', detail: 'Importar productos desde Excel o CSV', roles: ['Worker', 'Admin'] },
  { path: '/admin/reportes', label: 'Reportes', detail: 'Ventas, productos más vendidos y stock', roles: ['Admin'] },
  { path: '/admin/pagos', label: 'Incidencias de pago', detail: 'Pagos Webpay sin confirmar o sin stock', roles: ['Admin'] },
  { path: '/admin/correos', label: 'Correos fallidos', detail: 'Reintentar correos que no se enviaron', roles: ['Admin'] },
];

@Component({
  selector: 'app-staff-menu',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './staff-menu.html',
  styleUrl: './staff-menu.scss',
  host: {
    '(document:click)': 'closeOutside($event.target)',
    '(focusout)': 'closeOutside($event.relatedTarget)',
    '(keydown.escape)': 'closeWithKeyboard($event)',
  },
})
export class StaffMenu {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly session = inject(SessionService);
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  protected readonly open = signal(false);
  protected readonly account = computed(() => this.session.current()?.account ?? null);
  protected readonly links = computed(() => {
    const role = this.account()?.role;
    return role ? LINKS.filter(link => link.roles.includes(role)) : [];
  });
  protected readonly roleLabel = computed(() => this.account()?.role === 'Admin' ? 'Administrador' : 'Trabajador');

  constructor() {
    inject(Router).events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationStart) this.open.set(false);
    });
  }

  protected closeOutside(target: EventTarget | null) {
    if (this.open() && !(target instanceof Node && this.host.nativeElement.contains(target))) this.open.set(false);
  }

  protected closeWithKeyboard(event: Event) {
    if (!this.open()) return;
    event.preventDefault();
    this.open.set(false);
    this.trigger()?.nativeElement.focus();
  }
}
