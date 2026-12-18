export interface Product {
  id: number;
  sku: string;
  name: string;
  category: string;
  presentation: string;
  price: number;
  stock: number;
  imageUrl: string | null;
}

export interface ProductStockAlert {
  id: number;
  sku: string;
  name: string;
  category: string;
  presentation: string;
  price: number;
  stock: number;
  stockMin: number;
  imageUrl: string | null;
}