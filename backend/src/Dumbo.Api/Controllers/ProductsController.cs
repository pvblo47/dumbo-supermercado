using Dumbo.Api.Contracts;
using Dumbo.Application.Abstractions;
using Dumbo.Application.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductCatalog catalog) : ControllerBase
{
    // Roles authorized to manage the catalog. NF02: account status and session version
    // are revalidated on every protected request, matching the rest of the API.
    private const string StaffRoles = "Worker,Admin";

    // Up to 10 images at 2 MB each, plus multipart form-data overhead.
    private const long MaxUploadRequestBytes = 22L * 1024 * 1024;

    /// <summary>Public catalog listing. Does not expose internal fields such as minimum stock.</summary>
    [HttpGet]
    public Task<IReadOnlyList<ProductSummary>> List(CancellationToken cancellationToken) =>
        catalog.ListAsync(cancellationToken);

    /// <summary>
    /// Closed option lists (categories and units) for building the creation form
    /// </summary>
    [HttpGet("options")]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType<ProductFormOptions>(StatusCodes.Status200OK)]
    public ActionResult<ProductFormOptions> Options() =>
        new ProductFormOptions(ProductOptions.Categories, ProductOptions.Units);

    /// <summary>
    /// Creates a new product manually for authorized staff roles
    /// </summary>
    [HttpPost]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType<ProductDetail>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict)]

    public async Task<IActionResult> Create(
        [FromBody] CreateProductRequest request,
        [FromServices] CreateProductUseCase useCase,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(
            new ProductInput(
                request.Sku, request.Name, request.Description, request.Category, request.Presentation,
                request.UnitOfMeasure, request.Price, request.Stock, request.StockMin, request.ImageUrl),
            cancellationToken);

        return result.Outcome switch
        {
            CreateProductOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Product),
            CreateProductOutcome.SkuTaken => Failure(
                StatusCodes.Status409Conflict, CreateProductUseCase.SkuTakenMessage,
                "SKU_ALREADY_REGISTERED", result.Errors!),
            _ => Failure(
                StatusCodes.Status400BadRequest, "Hay datos que corregir", "VALIDATION_ERROR", result.Errors!)
        };
    }

    /// <summary>
    /// Uploads one or more JPG/PNG product images. Each file is processed independently,
    /// and the response reports which files were uploaded along with rejection reasons for any
    /// invalid ones. Each image's normalized name serves as the reference used during product
    /// creation and bulk imports.
    /// </summary>
    [HttpPost("images")]
    [Authorize(Roles = StaffRoles)]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadRequestBytes)]
    [ProducesResponseType<UploadImagesResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UploadImages(
        [FromForm] List<IFormFile> files,
        [FromServices] UploadProductImagesUseCase useCase,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0)
            return Failure(StatusCodes.Status400BadRequest, "Hay datos que corregir", "VALIDATION_ERROR",
                new Dictionary<string, string[]> { ["files"] = ["Adjunta al menos una imagen"] });

        if (files.Count > ProductImages.MaxFilesPerRequest)
            return Failure(StatusCodes.Status400BadRequest, "Hay datos que corregir", "VALIDATION_ERROR",
                new Dictionary<string, string[]>
                {
                    ["files"] = [$"Puedes subir hasta {ProductImages.MaxFilesPerRequest} imágenes por vez"]
                });

        var items = files
            .Select(file => new ImageUploadItem(file.FileName, file.Length, file.OpenReadStream))
            .ToList();

        return Ok(await useCase.ExecuteAsync(items, cancellationToken));
    }

    // Builds a ValidationProblemDetails payload with a domain error code extension for 400/409 responses.
    private static ObjectResult Failure(
        int status, string title, string code, Dictionary<string, string[]> errors)
    {
        var problem = new ValidationProblemDetails(errors) { Status = status, Title = title };
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }
}