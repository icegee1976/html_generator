using HtmlGnrtrApp.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = DocumentConversionService.MaxUploadBytes;
});
builder.Services.AddSingleton<DocumentConversionService>();

var app = builder.Build();
var conversionService = app.Services.GetRequiredService<DocumentConversionService>();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(conversionService.JobOutputRoot),
    RequestPath = "/jobs"
});

app.MapGet("/api/formats", (DocumentConversionService service) => Results.Json(new
{
    formats = service.SupportedExtensions.OrderBy(extension => extension).ToArray(),
    officeEngine = service.OfficeEngineDisplayName,
    maxUploadMb = DocumentConversionService.MaxUploadSizeMb,
    ocrLanguages = service.AvailableOcrLanguages,
    outputs = new[] { "zip", "single-html" }
}));

app.MapPost("/api/convert", async (HttpRequest request, DocumentConversionService service, CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "請使用 multipart/form-data 上傳文件。" });
    }

    var form = await request.ReadFormAsync(cancellationToken);
    var file = form.Files["file"] ?? form.Files.FirstOrDefault();

    if (file is null || file.Length == 0)
    {
        return Results.BadRequest(new { error = "請先選擇要轉換的文件。" });
    }

    try
    {
        var options = new ConversionOptions(
            form["ocrLanguage"].FirstOrDefault(),
            form["pageRange"].FirstOrDefault());
        var result = await service.ConvertAsync(file, options, cancellationToken);
        return Results.Json(result);
    }
    catch (UnsupportedDocumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
    catch (DocumentConversionException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status500InternalServerError);
    }
});

app.MapGet("/api/jobs/{jobId}/download", (string jobId, DocumentConversionService service) =>
{
    var archivePath = service.TryGetArchivePath(jobId);
    if (archivePath is null || !File.Exists(archivePath))
    {
        return Results.NotFound();
    }

    return Results.File(archivePath, "application/zip", $"{jobId}.zip");
});

app.MapGet("/api/jobs/{jobId}/single", (string jobId, DocumentConversionService service) =>
{
    var htmlPath = service.TryGetSingleHtmlPath(jobId);
    if (htmlPath is null || !File.Exists(htmlPath))
    {
        return Results.NotFound();
    }

    return Results.File(htmlPath, "text/html; charset=utf-8", Path.GetFileName(htmlPath));
});

app.MapGet("/api/health", () => Results.Json(new { ok = true }));

app.Run();
