using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Application.Abstractions;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// End-to-end product image upload tests (RF-004) against PostgreSQL and an isolated temporary
/// folder: storage and public serving, product reference validation, independent per-file
/// rejection, and role-based authorization.
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductImageEndpointTests
{
    private static readonly byte[] Png = ImageSamples.Create(false);

    // Test fixture pointing the image directory to a dedicated temporary folder per test.
    private sealed class Env : IAsyncDisposable
    {
        private readonly CartEndpointTests.Scenario scenario;

        private Env(CartEndpointTests.Scenario scenario, string folder, WebApplicationFactory<Program> factory)
        {
            this.scenario = scenario;
            Folder = folder;
            Factory = factory;
        }

        public string Folder { get; }
        public WebApplicationFactory<Program> Factory { get; }
        public User Worker => scenario.Worker;
        public User Customer => scenario.Customer;

        public static async Task<Env> StartAsync()
        {
            var scenario = await CartEndpointTests.Scenario.StartAsync();
            var folder = Path.Combine(Path.GetTempPath(), $"dumbo-images-{Guid.NewGuid():N}");
            var factory = scenario.Factory.WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ProductImages:Path"] = folder + Path.DirectorySeparatorChar
                    })));
            return new Env(scenario, folder, factory);
        }

        // Issue the bearer token from the same server instance that validates it.
        public HttpClient CreateClient(User account)
        {
            using var scope = Factory.Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<IAccessTokenIssuer>().Issue(account);
            var client = Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await scenario.DisposeAsync();
            try { Directory.Delete(Folder, recursive: true); } catch (IOException) { }
        }
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, params (string Name, byte[] Bytes)[] files)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (name, bytes) in files)
            form.Add(new ByteArrayContent(bytes), "files", name);
        return await client.PostAsync("/api/products/images", form);
    }

    private static object ProductBody(string sku, string? imageUrl) => new
    {
        sku, name = "Producto con imagen", category = "Despensa", unitOfMeasure = "Unidad",
        price = 1500, stock = 5, stockMin = 1, imageUrl
    };

    private static string NewSku() => $"IMG-{Guid.NewGuid():N}".ToUpperInvariant();

    [PostgresFact]
    public async Task An_uploaded_image_is_published_and_can_be_referenced_by_a_product()
    {
        await using var env = await Env.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var stem = $"prueba-{Guid.NewGuid():N}";

        using var upload = await UploadAsync(worker, ($"{stem}.PNG", Png));

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var body = await upload.Content.ReadFromJsonAsync<JsonElement>();
        var uploaded = Assert.Single(body.GetProperty("uploaded").EnumerateArray());
        var imageUrl = $"/api/media/products/{stem}.png";
        Assert.Equal($"{stem}.png", uploaded.GetProperty("fileName").GetString());
        Assert.Equal(imageUrl, uploaded.GetProperty("imageUrl").GetString());
        Assert.Empty(body.GetProperty("rejected").EnumerateArray());

        // Publicly accessible without authentication and served with nosniff to prevent MIME sniffing.
        using var anonymous = env.Factory.CreateClient();
        using var served = await anonymous.GetAsync(imageUrl);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(Png, await served.Content.ReadAsByteArrayAsync());

        // Product references the uploaded image and the public catalog exposes its imageUrl.
        var sku = NewSku();
        using var created = await worker.PostAsJsonAsync("/api/products", ProductBody(sku, imageUrl));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(imageUrl, (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("imageUrl").GetString());

        var catalog = await anonymous.GetFromJsonAsync<JsonElement>("/api/products");
        var listed = catalog.EnumerateArray().Single(item => item.GetProperty("sku").GetString() == sku);
        Assert.Equal(imageUrl, listed.GetProperty("imageUrl").GetString());
        await env.Factory.DisposeAsync();
        await using var restarted = await CartEndpointTests.Scenario.StartAsync(builder =>
            builder.UseSetting("ProductImages:Path", env.Folder));
        using var reader = restarted.Factory.CreateClient();
        Assert.Equal(Png, await reader.GetByteArrayAsync(imageUrl));
        File.Delete(Path.Combine(env.Folder, $"{stem}.png"));
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync(imageUrl)).StatusCode);
    }

    [PostgresFact]
    public async Task A_product_cannot_reference_an_image_that_was_never_uploaded_or_an_external_link()
    {
        await using var env = await Env.StartAsync();
        using var worker = env.CreateClient(env.Worker);

        foreach (var imageUrl in new[] { "/api/media/products/no-existe.png", "https://cdn.example.cl/foto.jpg" })
        {
            var sku = NewSku();
            using var response = await worker.PostAsJsonAsync("/api/products", ProductBody(sku, imageUrl));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(problem.GetProperty("errors").TryGetProperty("imageUrl", out _));

            await using var scope = env.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            Assert.False(await db.Set<Product>().AnyAsync(product => product.Sku == sku));
        }
    }

    [PostgresFact]
    public async Task Each_file_is_judged_on_its_own_and_existing_names_are_not_overwritten()
    {
        await using var env = await Env.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var stem = $"unica-{Guid.NewGuid():N}";
        using var first = await UploadAsync(worker, ($"{stem}.png", Png));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await UploadAsync(worker,
            ($"{stem}.png", Png),                                 // Duplicate name: rejected
            ($"otra-{Guid.NewGuid():N}.png", Png),                // Valid file: still uploaded
            ("animada.gif", Png),                                 // Disallowed extension
            ($"falsa-{Guid.NewGuid():N}.png", "texto"u8.ToArray())); // Invalid image content

        var body = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(body.GetProperty("uploaded").EnumerateArray());
        Assert.Equal(["IMAGE_ALREADY_EXISTS", "INVALID_IMAGE_NAME", "INVALID_IMAGE_CONTENT"],
            body.GetProperty("rejected").EnumerateArray()
            .Select(item => item.GetProperty("code").GetString()!)
            .ToArray());
    }

    [PostgresFact]
    public async Task A_path_in_the_file_name_never_escapes_the_images_folder()
    {
        await using var env = await Env.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var stem = $"evil-{Guid.NewGuid():N}";

        using var upload = await UploadAsync(worker, ($"..\\..\\{stem}.png", Png));

        var body = await upload.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"{stem}.png", Assert.Single(body.GetProperty("uploaded").EnumerateArray()).GetProperty("fileName").GetString());
        Assert.True(File.Exists(Path.Combine(env.Folder, $"{stem}.png")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(env.Folder)!, $"{stem}.png")));
    }

    [PostgresFact]
    public async Task Only_staff_can_upload_images()
    {
        await using var env = await Env.StartAsync();

        using var anonymous = env.Factory.CreateClient();
        using var noToken = await UploadAsync(anonymous, ("pan.png", Png));
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);

        using var customer = env.CreateClient(env.Customer);
        using var forbidden = await UploadAsync(customer, ("pan.png", Png));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.False(File.Exists(Path.Combine(env.Folder, "pan.png")));
    }
}
