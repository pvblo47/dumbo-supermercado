/** Respuestas de GET /api/admin/reports/* (docs/CONTRATO_REPORTES.md). */
export interface ReportEnvelope<T> {
  corte: string | null;
  filasInvalidasDelCorte: number;
  sinDatos: boolean;
  mensaje: string | null;
  datos: T | null;
}

export interface DailyOrders {
  dia: string;
  pedidos: number;
}

export interface SalesSummary {
  ventas: number;
  pedidos: number;
  ticketPromedio: number;
  unidadesPromedio: number;
  pedidosPorDia: DailyOrders[];
}

/** Pedidos pagados que no se suman a las ventas. Abarca todas las categorías. */
export interface SalesExclusions {
  pedidos: number;
  importe: number;
  motivos: { motivo: string; pedidos: number }[];
  pedidosSinFecha: number;
  importeSinFecha: number;
}

export interface ProductRanking {
  productoId: number;
  nombre: string;
  unidades: number;
}

export interface CategoryRanking {
  categoria: string;
  unidades: number;
}

export interface CategoryStock {
  categoria: string;
  unidad: string;
  stock: number;
}

/** Fechas en formato AAAA-MM-DD, ambas incluidas. Sin fechas se consulta todo el histórico. */
export interface ReportFilters {
  from: string | null;
  to: string | null;
  category: string | null;
}

export interface SalesReport {
  summary: ReportEnvelope<SalesSummary> & { exclusiones: SalesExclusions };
  products: ReportEnvelope<ProductRanking[]>;
  categories: ReportEnvelope<CategoryRanking[]>;
  stock: ReportEnvelope<CategoryStock[]>;
}
