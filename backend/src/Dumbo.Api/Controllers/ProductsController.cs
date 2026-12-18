using Dumbo.Api.Contracts;
using Dumbo.Application.Abstractions;
using Dumbo.Application.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Dumbo.Application.Products.Import;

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

    // Allows a 5 MB import file plus multipart/form-data framing overhead.
    private const long MaxImportRequestBytes = 6L * 1024 * 1024;

    /// <summary>Public catalog listing. Does not expose internal fields such as minimum stock.</summary>
    [HttpGet]
    public Task<IReadOnlyList<ProductSummary>> List(CancellationToken cancellationToken) =>
        catalog.ListAsync(cancellationToken);


    /// <summary>
    /// Returns products whose current stock is at or below their configured minimum.
    /// Restricted to authorized staff roles.
    /// </summary>
    [HttpGet("stock-alerts")]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType<IReadOnlyList<ProductDetail>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductDetail>>> GetStockAlerts(
        [FromServices] GetStockAlertsUseCase useCase,
        CancellationToken cancellationToken)
    {
        var alerts = await useCase.ExecuteAsync(cancellationToken);
        return Ok(alerts);
    }

    /// <summary>
    /// Closed option lists (categories and units) for building the creation form
    /// </summary>
    [HttpGet("options")]
    [Authorize(Roles = StaffRoles)]
    [ProducesResponseType<ProductFormOptions>(StatusCodes.Status200OK)]
    public ActionResult<ProductFormOptions> Options() =>
        new ProductFormOptions(ProductOptions.Categories, ProductOptions.Units);

    
    /// <summary>
    /// Confirms a bulk import: re-validates the entire file and persists the full batch in a
    /// single transaction. If any error occurs, nothing is saved and it returns 422 with the same
    /// validation report. File-level issues return 400/413.
    /// </summary>
    [HttpPost("import")]
    [Authorize(Roles = StaffRoles)]
    [RequestSizeLimit(MaxImportRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportRequestBytes)]
    [ProducesResponseType<ProductImportResultResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProductImportValidationResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> ImportProducts(
        [FromForm] IFormFile file,
        [FromServices] ImportProductsUseCase useCase,
        CancellationToken cancellationToken)
    {
        var rejected = CheckImportFile(file, out var format);
        if (rejected is not null)
            return rejected;

        await using var stream = file.OpenReadStream();
        var result = await useCase.ExecuteAsync(stream, format, cancellationToken);

        return result.Outcome switch
        {
            ProductImportOutcome.Imported =>
                StatusCode(StatusCodes.Status201Created, new ProductImportResultResponse(result.ImportedCount)),
            ProductImportOutcome.InvalidFile =>
                ImportProblem(StatusCodes.Status400BadRequest, result.FileError!, "INVALID_IMPORT_FILE"),
            _ => UnprocessableEntity(ProductImportValidationResponse.From(result.Report!))
        };
    }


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

    
    /// <summary>
    /// Downloads the official bulk-import template (<c>.xlsx</c> by default, or <c>.csv</c> when
    /// <c>?format=csv</c> is specified).
    /// </summary>
    [HttpGet("import/template")]
    [Authorize(Roles = StaffRoles)]
    public IActionResult DownloadImportTemplate(
        [FromQuery] string? format, [FromServices] IProductTemplateWriter writer)
    {
        var selected = ImportFileFormat.Xlsx;
        if (!string.IsNullOrWhiteSpace(format) && !ProductImportTemplate.TryParseFormat(format, out selected))
            return ImportProblem(StatusCodes.Status400BadRequest, "El formato debe ser xlsx o csv", "INVALID_IMPORT_FORMAT");

        return File(
            writer.Write(selected), ProductImportTemplate.ContentType(selected),
            ProductImportTemplate.TemplateFileName(selected));
    }

    [HttpPost("import/validate")]
    [Authorize(Roles = StaffRoles)]
    [RequestSizeLimit(MaxImportRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportRequestBytes)]
    [ProducesResponseType<ProductImportValidationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> ValidateImport(
        [FromForm] IFormFile file,
        [FromServices] ValidateProductImportUseCase useCase,
        CancellationToken cancellationToken)
    {
        var rejected = CheckImportFile(file, out var format);
        if (rejected is not null)
            return rejected;

        await using var stream = file.OpenReadStream();
        var report = await useCase.ExecuteAsync(stream, format, cancellationToken);

        if (report.Outcome == ImportValidationOutcome.InvalidFile)
            return ImportProblem(StatusCodes.Status400BadRequest, report.FileError!, "INVALID_IMPORT_FILE");

        return Ok(ProductImportValidationResponse.From(report));
    }

    // Builds a standardized RFC 7807 / ProblemDetails response with a machine-readable error code.
    private ObjectResult ImportProblem(int status, string title, string code) =>
        Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });



    // Builds a ValidationProblemDetails payload with a domain error code extension for 400/409 responses.
    private static ObjectResult Failure(
        int status, string title, string code, Dictionary<string, string[]> errors)
    {
        var problem = new ValidationProblemDetails(errors) { Status = status, Title = title };
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }

    // Comprobaciones del archivo antes de leerlo, compartidas por validar y confirmar
    private IActionResult? CheckImportFile(IFormFile file, out ImportFileFormat format)
    {
        format = default;
        if (file.Length == 0)
            return ImportProblem(StatusCodes.Status400BadRequest, "El archivo está vacío", "INVALID_IMPORT_FILE");
        if (file.Length > ProductImportTemplate.MaxFileBytes)
            return ImportProblem(StatusCodes.Status413PayloadTooLarge,
                "El archivo supera el máximo de 5 MB", "IMPORT_FILE_TOO_LARGE");
        if (!ProductImportTemplate.TryGetFormat(file.FileName, out format))
            return ImportProblem(StatusCodes.Status400BadRequest,
                "El archivo debe ser .xlsx o .csv", "INVALID_IMPORT_FILE");

        return null;
    }
}