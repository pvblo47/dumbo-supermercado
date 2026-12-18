export interface ProductFormOptions {
  categories: string[];
  units: string[];
}

export interface NewProduct {
  sku: string;
  name: string;
  description: string | null;
  category: string;
  presentation: string | null;
  unitOfMeasure: string;
  price: number;
  stock: number;
  stockMin: number;
  imageUrl: string | null;
}

export interface ProductCreated extends NewProduct {
  id: number;
}

export interface UploadedImage {
  fileName: string;
  imageUrl: string;
}

export interface RejectedImage {
  originalName: string;
  code: string;
  reason: string;
}

export interface ImageUploadResult {
  uploaded: UploadedImage[];
  rejected: RejectedImage[];
}

export interface ImportRowError {
  row: number;
  column: string | null;
  reason: string;
  message: string;
}

export interface ImportReport {
  valid: boolean;
  totalRows: number;
  productCount: number;
  totalErrors: number;
  errors: ImportRowError[];
}

export type TemplateFormat = 'xlsx' | 'csv';

export const MAX_IMAGES_PER_UPLOAD = 10;
export const MAX_IMAGE_BYTES = 2 * 1024 * 1024;
export const MAX_IMPORT_BYTES = 5 * 1024 * 1024;
