using Dumbo.Api.Extensions;
using Dumbo.Api.Workers;
using Dumbo.Application.Accounts;
using Dumbo.Application.Carts;
using Dumbo.Infrastructure;
using Dumbo.Application.Clients;
using Dumbo.Application.EmailOutbox;
using Dumbo.Application.Products;
using Dumbo.Infrastructure.Media;
using Microsoft.Extensions.FileProviders;
using Dumbo.Application.Products.Import;

var builder = WebApplication.CreateBuilder(args);


builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();


builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddDumboJwtAuthentication();
builder.Services.AddScoped<AddCartItemUseCase>();
builder.Services.AddScoped<RegisterClientUseCase>();  
builder.Services.AddScoped<LoginUseCase>();                   
builder.Services.AddScoped<GetCurrentAccountUseCase>();      
builder.Services.AddScoped<RequestPasswordRecoveryUseCase>();   
builder.Services.AddScoped<SetPasswordWithTokenUseCase>();     
builder.Services.AddScoped<ProcessEmailOutboxUseCase>();     
builder.Services.AddScoped<CreateClientByStaffUseCase>();
builder.Services.AddScoped<ResendActivationLinkUseCase>();
builder.Services.AddScoped<ListClientsUseCase>();
builder.Services.AddScoped<GetClientUseCase>();
builder.Services.AddScoped<UpdateClientUseCase>();
builder.Services.AddScoped<ChangeClientStatusUseCase>();   
builder.Services.AddScoped<ChangeAccountLifecycleUseCase>();
builder.Services.AddScoped<ListFailedEmailsUseCase>();
builder.Services.AddScoped<RetryFailedEmailUseCase>();
builder.Services.AddScoped<SetCartItemQuantityUseCase>();
builder.Services.AddScoped<RemoveCartItemUseCase>();
builder.Services.AddScoped<CreateProductUseCase>();
builder.Services.AddScoped<GetStockAlertsUseCase>();
builder.Services.AddScoped<UploadProductImagesUseCase>();
builder.Services.AddScoped<ValidateProductImportUseCase>();
builder.Services.AddScoped<ImportProductsUseCase>();
builder.Services.AddScoped<ReviewCheckoutUseCase>();
builder.Services.AddScoped<ReserveCheckoutUseCase>();

builder.Services.AddHostedService<EmailOutboxWorker>();
builder.Services.AddHostedService<WebpayReconciliationWorker>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Staff-uploaded product images. They are public (displayed in the catalog) and served
// under /api/ so traffic passes through the existing nginx proxy without extra configuration.
var imageSettings = app.Services.GetRequiredService<ProductImageSettings>();
Directory.CreateDirectory(imageSettings.RootPath);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.GetFullPath(imageSettings.RootPath)),
    RequestPath = "/api/media/products",
    OnPrepareResponse = context =>
    {
        // File names are never overwritten, so a URLs content is immutable and safe to cache.
        context.Context.Response.Headers["Cache-Control"] = "public,max-age=86400";
        context.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    }
});

// Order matters: authenticate caller identity first, then enforce authorization rules.
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();

// Exposed partial entry point for integration tests (WebApplicationFactory<Program>).
public partial class Program;
