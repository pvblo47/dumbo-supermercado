const { defineConfig } = require('@playwright/test');
const root = process.env.DUMBO_E2E_ROOT;
if (!root || !process.env.DUMBO_DEMO_PASSWORD) throw Error('Ejecuta e2e/run.ps1');
module.exports = defineConfig({
  workers: 1,
  retries: 0,
  reporter: 'list',
  use: { channel: 'chrome', baseURL: 'http://127.0.0.1:14280', actionTimeout: 6500 },
  webServer: [
    {
      command: 'dotnet ../backend/src/Dumbo.Api/bin/Release/net10.0/Dumbo.Api.dll',
      url: 'http://127.0.0.1:15880/api/health/ready',
      env: {
        ASPNETCORE_URLS: 'http://127.0.0.1:15880',
        ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
        ASPNETCORE_CONTENTROOT: root,
        App__PublicBaseUrl: 'http://127.0.0.1:14280',
        ConnectionStrings__Dumbo: 'Host=127.0.0.1;Port=58180;Database=dumbo_demo_h3;Username=postgres',
        Jwt__Key: require('node:crypto').randomBytes(48).toString('hex'),
        Resend__ApiKey: ' ', Webpay__ApiKey: ' ', Webpay__CommerceCode: ' ',
      },
    },
    {
      cwd: '../frontend',
      command: 'node node_modules/@angular/cli/bin/ng.js serve --host 127.0.0.1 --port 14280 --proxy-config ../e2e/proxy.json',
      url: 'http://127.0.0.1:14280', timeout: 120000,
    },
  ],
});
