import { Routes } from '@angular/router';
import { roleGuard } from './core/auth/role.guard';
import { SystemStatusPage } from './features/system-status/system-status-page';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/home/home-page').then(m => m.HomePage),
    title: 'Dumbo Supermercados',
  },
  {
    path: 'perfil',
    loadComponent: () => import('./features/account/profile').then(m => m.Profile),
    title: 'Dumbo · Mi cuenta',
  },
  {
    path: 'catalogo',
    loadComponent: () => import('./features/products/product-list/product-list').then(m => m.ProductList),
    title: 'Dumbo · Catálogo',
  },
  {
    path: 'catalogo/producto/:id',
    loadComponent: () => import('./features/products/product-detail/product-detail').then(m => m.ProductDetail),
    title: 'Dumbo · Producto',
  },
  {
    path: 'carrito',
    loadComponent: () => import('./features/cart/cart-page/cart-page').then(m => m.CartPage),
    title: 'Dumbo · Carrito',
  },
  {
    path: 'compra/revision',
    loadComponent: () => import('./features/cart/checkout-review-page/checkout-review-page').then(m => m.CheckoutReviewPage),
    title: 'Dumbo · Datos y pago',
  },
  {
    path: 'compra/confirmacion/:orderId',
    loadComponent: () => import('./features/cart/checkout-confirmation-page/checkout-confirmation-page').then(m => m.CheckoutConfirmationPage),
    title: 'Dumbo · Confirmación',
  },
  {
    path: 'favoritos',
    loadComponent: () => import('./features/favorites/favorites-page/favorites-page').then(m => m.FavoritesPage),
    title: 'Dumbo · Favoritos',
  },
  {
    path: 'login',
    loadComponent: () => import('./features/account/login-page/login-page').then(m => m.LoginPage),
    title: 'Dumbo · Iniciar sesión',
  },
  {
    path: 'registro',
    loadComponent: () => import('./features/account/register-page/register-page').then(m => m.RegisterPage),
    title: 'Dumbo · Crear cuenta',
  },
  {
    path: 'recuperar-contrasena',
    loadComponent: () => import('./features/account/forgot-password-page/forgot-password-page').then(m => m.ForgotPasswordPage),
    title: 'Dumbo · Recuperar contraseña',
  },
  // Rutas de los enlaces que llegan por correo (ver ProcessEmailOutboxUseCase en el backend).
  {
    path: 'activar-cuenta',
    loadComponent: () => import('./features/account/set-password-page/set-password-page').then(m => m.SetPasswordPage),
    data: { kind: 'activation' },
    title: 'Dumbo · Activar cuenta',
  },
  {
    path: 'restablecer-contrasena',
    loadComponent: () => import('./features/account/set-password-page/set-password-page').then(m => m.SetPasswordPage),
    data: { kind: 'reset' },
    title: 'Dumbo · Nueva contraseña',
  },
  {
    path: 'gestion',
    canActivate: [roleGuard('Admin', 'Worker')],
    loadComponent: () => import('./features/staff/workspace').then(m => m.Workspace),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./features/staff/overview').then(m => m.Overview), title: 'Dumbo · Resumen' },
      {
        path: 'clientes',
        canActivate: [roleGuard('Worker', 'Admin')],
        loadComponent: () => import('./features/staff/accounts-page/accounts-page').then(m => m.AccountsPage),
        data: { kind: 'clients' },
        title: 'Dumbo · Gestión de clientes',
      },
      {
        path: 'trabajadores',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/staff/accounts-page/accounts-page').then(m => m.AccountsPage),
        data: { kind: 'workers' },
        title: 'Dumbo · Gestión de trabajadores',
      },
      {
        path: 'productos/nuevo',
        canActivate: [roleGuard('Worker', 'Admin')],
        loadComponent: () => import('./features/staff/product-form-page/product-form-page').then(m => m.ProductFormPage),
        title: 'Dumbo · Nuevo producto',
      },
      {
        path: 'productos/carga-masiva',
        canActivate: [roleGuard('Worker', 'Admin')],
        loadComponent: () => import('./features/staff/product-import-page/product-import-page').then(m => m.ProductImportPage),
        title: 'Dumbo · Carga masiva de productos',
      },
    ],
  },
  {
    path: 'admin',
    canActivate: [roleGuard('Admin')],
    loadComponent: () => import('./features/staff/workspace').then(m => m.Workspace),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'reportes' },
      {
        path: 'reportes',
        loadComponent: () => import('./features/admin/reports-page/reports-page').then(m => m.ReportsPage),
        title: 'Dumbo · Reportes',
      },
      {
        path: 'pagos',
        loadComponent: () => import('./features/admin/payment-incidents-page/payment-incidents-page').then(m => m.PaymentIncidentsPage),
        title: 'Dumbo · Incidencias de pago',
      },
      {
        path: 'correos',
        loadComponent: () => import('./features/admin/failed-emails-page/failed-emails-page').then(m => m.FailedEmailsPage),
        title: 'Dumbo · Correos fallidos',
      },
    ],
  },
  // Sin enlace en la navegación: se abre solo con la URL /estado.
  { path: 'estado', component: SystemStatusPage, title: 'Dumbo · Estado del sistema' },
  { path: '**', redirectTo: '' },
];
