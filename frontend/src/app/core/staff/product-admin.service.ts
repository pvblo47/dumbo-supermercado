import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ImageUploadResult,
  ImportReport,
  NewProduct,
  ProductCreated,
  ProductFormOptions,
  TemplateFormat,
} from './product-admin.model';
import { StaffRequest } from './staff-request';

const PRODUCTS_URL = `${environment.apiBaseUrl}/products`;

@Injectable({ providedIn: 'root' })
export class ProductAdminService {
  private readonly http = inject(HttpClient);
  private readonly request = inject(StaffRequest);

  options(): Observable<ProductFormOptions> {
    return this.http.get<ProductFormOptions>(`${PRODUCTS_URL}/options`, this.request.options()).pipe(timeout(10000));
  }

  uploadImages(files: readonly File[]): Observable<ImageUploadResult> {
    const body = new FormData();
    for (const file of files) body.append('files', file, file.name);
    return this.http.post<ImageUploadResult>(`${PRODUCTS_URL}/images`, body, this.request.options()).pipe(timeout(60000));
  }

  create(product: NewProduct): Observable<ProductCreated> {
    return this.http.post<ProductCreated>(PRODUCTS_URL, product, this.request.options()).pipe(timeout(10000));
  }

  downloadTemplate(format: TemplateFormat): Observable<Blob> {
    const params = new HttpParams().set('format', format);
    return this.http.get(`${PRODUCTS_URL}/import/template`, { ...this.request.options(), params, responseType: 'blob' })
      .pipe(timeout(15000));
  }

  validateImport(file: File): Observable<ImportReport> {
    return this.http.post<ImportReport>(`${PRODUCTS_URL}/import/validate`, this.fileBody(file), this.request.options())
      .pipe(timeout(60000));
  }

  confirmImport(file: File): Observable<number> {
    return this.http.post<{ imported: number }>(`${PRODUCTS_URL}/import`, this.fileBody(file), this.request.options())
      .pipe(timeout(60000), map(result => result.imported));
  }

  private fileBody(file: File) {
    const body = new FormData();
    body.append('file', file, file.name);
    return body;
  }
}
