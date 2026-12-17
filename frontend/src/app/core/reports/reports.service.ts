import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { forkJoin, map, Observable, retry, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { StaffRequest } from '../staff/staff-request';
import { ReportEnvelope, ReportFilters, SalesReport } from './report.model';

const REPORTS_URL = `${environment.apiBaseUrl}/admin/reports`;

export class CutoffMismatchError extends Error {
  constructor() {
    super('Los indicadores pertenecen a cortes distintos.');
  }
}

function sameCutoff(report: SalesReport) {
  const cutoffs = [report.summary, report.products, report.categories, report.stock].map(part =>
    part.corte ? new Date(part.corte).getTime() : null);
  return cutoffs.every(value => value === cutoffs[0]);
}

@Injectable({ providedIn: 'root' })
export class ReportsService {
  private readonly http = inject(HttpClient);
  private readonly request = inject(StaffRequest);

  load(filters: ReportFilters): Observable<SalesReport> {
    return forkJoin({
      summary: this.read<SalesReport['summary']>('summary', filters, true),
      products: this.read<SalesReport['products']>('products', filters, true),
      categories: this.read<SalesReport['categories']>('categories', filters, true),
      stock: this.read<SalesReport['stock']>('stock-by-category', filters, false),
    }).pipe(
      map(report => {
        if (!sameCutoff(report)) throw new CutoffMismatchError();
        return report;
      }),
      retry({ count: 1, delay: error => { if (error instanceof CutoffMismatchError) return [0]; throw error; } }),
    );
  }

  private read<T extends ReportEnvelope<unknown>>(path: string, filters: ReportFilters, withDates: boolean) {
    let params = new HttpParams();
    if (withDates && filters.from) params = params.set('from', filters.from);
    if (withDates && filters.to) params = params.set('to', filters.to);
    if (filters.category) params = params.set('category', filters.category);
    return this.http.get<T>(`${REPORTS_URL}/${path}`, { ...this.request.options(), params }).pipe(timeout(15000));
  }
}
