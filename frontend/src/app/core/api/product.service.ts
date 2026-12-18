
import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Product, ProductStockAlert } from './product.model';

@Injectable({ providedIn: 'root' })
export class ProductService {
  private readonly http = inject(HttpClient);

  getProducts(): Observable<Product[]> {
    return this.http.get<Product[]>(`${environment.apiBaseUrl}/products`).pipe(timeout(8000));
  }

  getStockAlerts(): Observable<ProductStockAlert[]> {
    return this.http.get<ProductStockAlert[]>(
      `${environment.apiBaseUrl}/products/stock-alerts`
    ).pipe(timeout(8000));
  }
}
