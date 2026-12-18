import { Component, computed, effect, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SessionService } from '../../core/auth/session.service';
import { LINKS } from '../../shared/staff-menu/staff-menu';

const icons: Record<string,string> = {
  '/gestion':'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
  '/gestion/clientes':'M15 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2 M12 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0 M16 4a3.5 3.5 0 0 1 0 7 M18 14q4 1 4 6',
  '/gestion/trabajadores':'M4 5h16q2 0 2 2v12H2V7q0-2 2-2 M9 3h6v4H9z M10 11a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M5 16q3-4 6 0 M15 11h4 M15 15h3',
  '/gestion/productos/nuevo':'M3 7l9-5 9 5v10l-9 5-9-5z M3 7l9 5 9-5 M12 12v10 M7.5 4.5l9 5',
  '/gestion/productos/carga-masiva':'M12 16V3m-5 5 5-5 5 5 M3 15v4q0 2 2 2h14q2 0 2-2v-4',
  '/admin/reportes':'M3 3v18h18 M7 16v-5 M12 16V7 M17 16v-8',
  '/admin/pagos':'M2 5h20v14H2z M2 10h20 M6 15h4 M16 13v3 M16 18v.3',
  '/admin/correos':'M3 5h18v14H3z M3 7l9 6 9-6 M16 16l4 4m0-4-4 4',
};

@Component({
  selector:'app-workspace',
  imports:[RouterLink,RouterLinkActive,RouterOutlet],
  templateUrl:'./workspace.html', styleUrl:'./workspace.scss',
  host:{'(document:keydown.escape)':'close()', '(document:click)':'outside($event)'},
})
export class Workspace {
  private readonly router = inject(Router);
  private readonly session = inject(SessionService);
  protected readonly account = computed(() => this.session.current()?.account);
  protected readonly compact = signal(false);
  protected readonly drawer = signal(false);
  protected readonly profile = signal(false);
  protected readonly url = signal(this.router.url);
  protected readonly links = computed(() => LINKS.filter(l => l.roles.includes(this.account()?.role ?? 'Client')));
  protected readonly title = computed(() => this.links().find(l => l.path === this.url())?.label);
  protected readonly icons = icons;

  constructor() {
    this.router.events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationEnd) {
        this.url.set(event.urlAfterRedirects.split(/[?#]/)[0]);
        this.close();
      }
    });
    effect(() => {
      if (!this.account() && !this.session.restoring()) void this.router.navigateByUrl('/login');
    });
  }

  protected close() { this.profile.set(false); this.drawer.set(false); }
  protected outside(event: Event) {
    if (!(event.target as Element)?.closest('.identity')) this.profile.set(false);
  }
  protected leaveProfile(event: FocusEvent) {
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) this.profile.set(false);
  }
  protected logout() { this.session.signOut(); }
}
