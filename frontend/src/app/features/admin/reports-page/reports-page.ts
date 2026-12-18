import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription, TimeoutError } from 'rxjs';
import { addDays, daysBetween, isoDate } from '../../../core/reports/report-dates';
import { CategoryStock, ReportFilters, SalesReport } from '../../../core/reports/report.model';
import { CutoffMismatchError, ReportsService } from '../../../core/reports/reports.service';
import { ProductAdminService } from '../../../core/staff/product-admin.service';
import { FORBIDDEN_MESSAGE, isForbidden, StaffRequest } from '../../../core/staff/staff-request';
import { DumboLoader } from '../../../shared/dumbo-loader/dumbo-loader';
import { formatPrice } from '../../../shared/format-price';
import { CountUp } from '../../staff/motion/count-up.directive';
import { SlidingChips } from '../../staff/motion/sliding-chips.directive';

type Preset = 7 | 30 | 90 | 'all' | 'custom';

const MAX_RANGE_DAYS = 366;
const TOP_PRODUCTS = 8;
const PRESETS: { value: Preset; label: string }[] = [
  { value: 7, label: '7 días' },
  { value: 30, label: '30 días' },
  { value: 90, label: '90 días' },
  { value: 'all', label: 'Todo' },
  { value: 'custom', label: 'Personalizado' },
];

const EXCLUSION_REASONS: Record<string, string> = {
  DATOS_INCOMPLETOS: 'con datos incompletos',
  PRECIO_CERO: 'con productos a precio cero',
  TOTAL_DESCUADRADO: 'con un total que no cuadra',
};

const integer = new Intl.NumberFormat('es-CL');
const decimal = new Intl.NumberFormat('es-CL', { maximumFractionDigits: 2 });
const longDate = new Intl.DateTimeFormat('es-CL', { day: 'numeric', month: 'long', year: 'numeric' });
const shortDate = new Intl.DateTimeFormat('es-CL', { day: 'numeric', month: 'short' });
const weekdayDate = new Intl.DateTimeFormat('es-CL', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' });
const time = new Intl.DateTimeFormat('es-CL', { hour: '2-digit', minute: '2-digit' });

function asDate(day: string) {
  return new Date(`${day}T12:00:00`);
}

function niceMax(value: number) {
  if (value <= 0) return 1;
  const step = 10 ** Math.floor(Math.log10(value));
  return Math.ceil(value / step) * step;
}

function scaled<T>(items: T[], value: (item: T) => number) {
  const max = Math.max(1, ...items.map(value));
  return items.map(item => ({ ...item, width: (value(item) / max) * 100 }));
}

@Component({
  selector: 'app-reports-page',
  imports: [CountUp, DumboLoader, SlidingChips],
  templateUrl: './reports-page.html',
  styleUrls: ['../../staff/staff.scss', './reports-page.scss'],
})
export class ReportsPage {
  private readonly reports = inject(ReportsService);
  private readonly productAdmin = inject(ProductAdminService);
  private readonly request = inject(StaffRequest);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private loading?: Subscription;

  protected readonly presets = PRESETS;
  protected readonly skeletonBars = Array.from({ length: 18 }, (_, i) => 30 + ((i * 37) % 60));
  protected readonly price = formatPrice;
  protected readonly integer = (value: number) => integer.format(Math.round(value));
  protected readonly money = (value: number) => formatPrice(Math.round(value));
  protected readonly decimal = (value: number) => decimal.format(value);

  private readonly today = isoDate(new Date());
  protected readonly maxDate = this.today;
  protected readonly preset = signal<Preset>(30);
  protected readonly from = signal<string | null>(addDays(this.today, -29));
  protected readonly to = signal<string | null>(this.today);
  protected readonly category = signal<string | null>(null);
  protected readonly categoryOptions = signal<string[]>([]);
  protected readonly rangeError = signal('');

  protected readonly report = signal<SalesReport | null>(null);
  protected readonly busy = signal(false);
  protected readonly failure = signal('');
  protected readonly hovered = signal<number | null>(null);

  protected readonly cutoff = computed(() => {
    const report = this.report();
    const at = report?.summary.corte ?? report?.stock.corte;
    if (!at) return null;
    const date = new Date(at);
    return { date: longDate.format(date), time: time.format(date) };
  });

  protected readonly summary = computed(() => this.report()?.summary.datos ?? null);

  protected readonly exclusions = computed(() => {
    const data = this.report()?.summary.exclusiones;
    if (!data || (!data.pedidos && !data.pedidosSinFecha)) return null;
    const reasons = data.motivos.map(r => `${integer.format(r.pedidos)} ${EXCLUSION_REASONS[r.motivo] ?? r.motivo}`).join(', ');
    return { ...data, reasons };
  });

  protected readonly periodLabel = computed(() => {
    const from = this.from();
    const to = this.to();
    if (!from || !to) return 'Todo el histórico publicado';
    return from === to ? longDate.format(asDate(from)) : `${shortDate.format(asDate(from))} al ${longDate.format(asDate(to))}`;
  });

  protected readonly ordersChart = computed(() => {
    const daily = this.summary()?.pedidosPorDia ?? [];
    if (!daily.length) return { ticks: [], bars: [] };
    const byDay = new Map(daily.map(d => [d.dia, d.pedidos]));
    const first = this.from() ?? daily[0].dia;
    const last = this.to() ?? daily[daily.length - 1].dia;
    const days: { dia: string; pedidos: number }[] = [];
    for (let day = first; day <= last; day = addDays(day, 1)) days.push({ dia: day, pedidos: byDay.get(day) ?? 0 });

    const max = niceMax(Math.max(...days.map(d => d.pedidos)));
    const every = Math.max(1, Math.ceil(days.length / 8));
    return {
      ticks: [1, 0.5, 0].map(f => ({ label: integer.format(max * f), bottom: f * 100 })),
      bars: days.map((day, index) => ({
        ...day,
        height: (day.pedidos / max) * 100,
        label: index % every === 0 ? shortDate.format(asDate(day.dia)) : '',
        alt: (index / every) % 2 === 1,
        title: weekdayDate.format(asDate(day.dia)),
      })),
    };
  });

  protected readonly tooltip = computed(() => {
    const index = this.hovered();
    const bars = this.ordersChart().bars;
    if (index === null || !bars[index]) return null;
    const left = ((index + 0.5) / bars.length) * 100;
    return { ...bars[index], left: Math.min(88, Math.max(12, left)) };
  });

  protected readonly products = computed(() =>
    scaled((this.report()?.products.datos ?? []).slice(0, TOP_PRODUCTS), p => p.unidades));

  protected readonly categories = computed(() => scaled(this.report()?.categories.datos ?? [], c => c.unidades));

  protected readonly stock = computed(() => {
    const rows = this.report()?.stock.datos ?? [];
    const maxByUnit = new Map<string, number>();
    for (const row of rows) maxByUnit.set(row.unidad, Math.max(maxByUnit.get(row.unidad) ?? 0, row.stock));
    const groups = new Map<string, (CategoryStock & { width: number })[]>();
    for (const row of rows) {
      const width = ((row.stock / (maxByUnit.get(row.unidad) || 1)) * 100);
      groups.set(row.categoria, [...(groups.get(row.categoria) ?? []), { ...row, width }]);
    }
    return Array.from(groups, ([categoria, units]) => ({ categoria, units }));
  });

  constructor() {
    const params = this.route.snapshot.queryParamMap;
    const from = params.get('desde');
    const to = params.get('hasta');
    if (params.get('periodo') === 'todo') {
      this.preset.set('all');
      this.from.set(null);
      this.to.set(null);
    } else if (from && to && this.validRange(from, to) === '') {
      this.from.set(from);
      this.to.set(to);
      this.preset.set(this.matchPreset(from, to));
    }
    this.category.set(params.get('categoria'));
    this.loadCategories();
    this.load();
    inject(DestroyRef).onDestroy(() => this.loading?.unsubscribe());
  }

  protected load() {
    this.loading?.unsubscribe();
    this.failure.set('');
    this.busy.set(true);
    this.hovered.set(null);
    const filters: ReportFilters = { from: this.from(), to: this.to(), category: this.category() };
    this.loading = this.reports.load(filters).subscribe({
      next: report => {
        this.report.set(report);
        this.busy.set(false);
      },
      error: error => {
        this.busy.set(false);
        if (this.request.handleUnauthorized(error)) return;
        this.report.set(null);
        this.failure.set(this.describe(error));
      },
    });
  }

  protected selectPreset(preset: Preset) {
    const previous = this.preset();
    this.preset.set(preset);
    if (preset === 'custom') {
      this.from.update(value => value ?? addDays(this.today, -29));
      this.to.update(value => value ?? this.today);
      if (previous !== 'all') return;
      this.rangeError.set('');
      this.apply();
      return;
    }
    this.rangeError.set('');
    if (preset === 'all') {
      this.from.set(null);
      this.to.set(null);
    } else {
      this.to.set(this.today);
      this.from.set(addDays(this.today, -(preset - 1)));
    }
    this.apply();
  }

  protected changeDate(which: 'from' | 'to', value: string) {
    const from = which === 'from' ? value : this.from() ?? '';
    const to = which === 'to' ? value : this.to() ?? '';
    const problem = this.validRange(from, to);
    this.rangeError.set(problem);
    if (problem) return;
    this.from.set(from);
    this.to.set(to);
    this.apply();
  }

  protected selectCategory(value: string) {
    this.category.set(value || null);
    this.apply();
  }

  protected showLast30() {
    this.category.set(null);
    this.selectPreset(30);
  }

  private loadCategories() {
    this.productAdmin.options().subscribe({
      next: options => this.categoryOptions.set(options.categories),
      error: error => this.request.handleUnauthorized(error),
    });
  }

  private apply() {
    const all = this.preset() === 'all';
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        periodo: all ? 'todo' : null,
        desde: all ? null : this.from(),
        hasta: all ? null : this.to(),
        categoria: this.category(),
      },
      replaceUrl: true,
    });
    this.load();
  }

  private validRange(from: string, to: string) {
    if (!from || !to) return 'Indica ambas fechas.';
    if (from > to) return 'La fecha de inicio debe ser anterior o igual a la de término.';
    if (to > this.today) return 'La fecha de término no puede ser posterior a hoy.';
    if (daysBetween(from, to) >= MAX_RANGE_DAYS) return 'El período puede abarcar como máximo un año.';
    return '';
  }

  private matchPreset(from: string, to: string): Preset {
    if (to !== this.today) return 'custom';
    const days = daysBetween(from, to) + 1;
    return days === 7 || days === 30 || days === 90 ? days : 'custom';
  }

  private describe(error: unknown) {
    if (isForbidden(error)) return FORBIDDEN_MESSAGE;
    if (error instanceof CutoffMismatchError) return 'Los indicadores no corresponden al mismo corte porque se está publicando uno nuevo. Intenta nuevamente en unos minutos.';
    if (error instanceof TimeoutError) return 'El servidor tardó demasiado en responder.';
    if (error instanceof HttpErrorResponse) {
      if (error.status === 503) return 'El servicio de reportes no está disponible en este momento. Intenta en unos minutos.';
      if (error.status === 400) return 'Revisa el período y la categoría seleccionados.';
    }
    return 'No pudimos conectar con el servidor. Intenta nuevamente en unos minutos.';
  }
}
