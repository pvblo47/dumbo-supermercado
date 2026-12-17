const { test, expect } = require('@playwright/test');
const password = process.env.DUMBO_DEMO_PASSWORD;
const button = (page, name) => page.getByRole('button', { name, exact: true });
const field = (page, name) => page.locator('[formControlName="' + name + '"]');
async function login(page, user) {
  await page.goto('/login');
  await field(page, 'email').fill(user + '@example.invalid');
  await page.locator('input[type=password]').fill(password);
  await page.locator('form button[type=submit]').click();
  await expect(page).not.toHaveURL(/\/login/);
}

test('Registro con revisión y confirmación', async ({ page }) => {
  await page.goto('/registro');
  for (const [key, value] of Object.entries({
    firstName: 'Elisa', lastName: 'Prueba', email: 'elisa@example.invalid', phone: '+56912345678'
  })) await field(page, key).fill(value);
  for (const input of await page.locator('input[type=password]').all()) await input.fill(password);
  await button(page, 'Revisar datos').click();
  await button(page, 'Confirmar datos').click();
  await page.locator('dialog[open] .primary').click();
  await expect(page.getByText(/¡Listo, Elisa/)).toBeVisible();
});

test('Recuperación de cuenta', async ({ page }) => {
  await page.goto('/recuperar-contrasena');
  await page.locator('input[type=email]').fill('bruno@example.invalid');
  await page.locator('form button[type=submit]').click();
  await expect(page.getByText('Revisa tu correo')).toBeVisible();
  const fs = require('node:fs');
  const path = require('node:path');
  const inbox = path.join(process.env.DUMBO_E2E_ROOT, 'dev-mail');
  let link;
  await expect.poll(() => {
    if (!fs.existsSync(inbox)) return false;
    for (const file of fs.readdirSync(inbox)) {
      const mail = fs.readFileSync(path.join(inbox, file), 'utf8');
      if (!mail.includes('Para: bruno@example.invalid')) continue;
      link = mail.match(/http:\/\/127\.0\.0\.1:14280\/restablecer-contrasena\?token=[\w%-]+/)?.[0];
      if (link) return true;
    }
    return false;
  }, { timeout: 18000 }).toBe(true);
  await page.goto(link);
  const inputs = page.locator('input[type=password]');
  await expect(inputs).toHaveCount(2);
  for (const input of await inputs.all()) await input.fill(password + 'Z');
  await page.locator('form button[type=submit]').click();
  await expect(page.getByText('Contraseña actualizada')).toBeVisible();
});

test('Catálogo, foto, vista rápida y ficha', async ({ page }) => {
  await page.goto('/catalogo');
  await page.getByPlaceholder('Buscar productos').fill('Arroz grano largo');
  await expect(page).toHaveURL(/q=Arroz/i);
  await page.keyboard.press('Escape');
  await expect.poll(() => page.getByAltText('Arroz grano largo').first().evaluate(img => img.naturalWidth)).toBeGreaterThan(0);
  await button(page, 'Ver detalle de Arroz grano largo').click();
  await page.getByText('Ver ficha del producto').click();
  await expect(page.getByRole('heading', { name: 'Arroz grano largo' })).toBeVisible();
});

test('Cliente agrega, modifica, revisa y quita su producto', async ({ page }) => {
  const cart = page.waitForResponse(r => r.url().endsWith('/api/cart'));
  await login(page, 'ana');
  expect((await cart).status()).toBe(200);
  await page.goto('/catalogo?q=Arroz');
  await button(page, 'Agregar Arroz grano largo al carrito').click();
  await button(page, 'Agregar una unidad').click();
  await expect(page.locator('app-add-to-cart .qty')).toHaveText(/2\s*en el carrito/);
  await page.goto('/carrito');
  await button(page, 'No agregar nada').click();
  await expect(page.locator('.subtotal')).toHaveText(/3\.380/);
  await page.getByText('Revisar compra', { exact: true }).click();
  await expect(page.locator('#payment-title')).toBeVisible();
  // La API local no inicia pagos. Simular solo la disponibilidad para probar el diálogo.
  await expect(button(page, 'Continuar a Webpay')).toBeDisabled();
  await page.route('**/api/checkout/review', async route => {
    const response = await route.fetch();
    await route.fulfill({ response, json: { ...await response.json(), paymentEnabled: true } });
  });
  await page.reload();
  await button(page, 'Continuar a Webpay').click();
  await page.locator('dialog[open]').getByText('Cancelar').click();
  await expect(page.locator('dialog[open]')).toHaveCount(0);
  await page.goto('/carrito');
  await page.locator('button.remove').click();
  await expect(page.getByText('Aún no agregas productos')).toBeVisible();
});

test('Trabajador accede a productos pero no a trabajadores', async ({ page }) => {
  await login(page, 'carla');
  await page.goto('/gestion/productos/nuevo');
  await expect(field(page, 'sku')).toBeVisible();
  for (const [key, value] of Object.entries({
    sku: 'E2E-ALTA', name: 'Arroz de ensayo', presentation: '1 kg',
    price: '1450', stock: '12', stockMin: '3'
  })) await field(page, key).fill(value);
  await field(page, 'category').selectOption({ label: 'Despensa' });
  await field(page, 'unitOfMeasure').selectOption({ label: 'Unidad' });
  await button(page, 'Revisar datos').click();
  await button(page, 'Confirmar datos').click();
  await page.locator('dialog[open] .primary').click();
  await expect(page.locator('#product-done-title')).toBeVisible();
  await page.goto('/gestion/trabajadores');
  await expect(page).toHaveURL('/');
});

test('Administrador accede a gestión de trabajadores', async ({ page }) => {
  await login(page, 'dario');
  await page.goto('/gestion/trabajadores');
  await expect(page.getByText('carla@example.invalid').first()).toBeVisible();
});

for (const valid of [false, true]) {
  test('CSV ' + (valid ? 'válido' : 'con precio negativo'), async ({ page }) => {
    await login(page, 'carla');
    await page.goto('/gestion/productos/carga-masiva');
    const csv = 'SKU,Nombre,Descripcion,Categoria,Presentacion,UnidadMedida,Precio,StockInicial,StockMinimo,Imagen\n' +
      'E2E-001,Arroz prueba,Grano largo,Despensa,1 kg,Unidad,' + (valid ? 1290 : -1) + ',10,2,\n';
    await page.locator('input[accept*=".csv"]').setInputFiles({
      name: 'productos.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)
    });
    await button(page, 'Validar archivo').click();
    if (!valid) {
      await expect(page.getByText('Descargar errores (CSV)')).toBeVisible();
      await expect(button(page, 'Incorporar 1 producto')).toHaveCount(0);
      return;
    }
    await button(page, 'Incorporar 1 producto').click();
    await page.locator('dialog[open] .primary').click();
    await expect(page.locator('#import-done-title')).toBeVisible();
  });
}
