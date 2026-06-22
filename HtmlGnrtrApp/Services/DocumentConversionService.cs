using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace HtmlGnrtrApp.Services;

public sealed class DocumentConversionService
{
    private const int ConversionTimeoutMs = 120_000;
    private static readonly string[] KnownLibreOfficePaths =
    {
        @"C:\Program Files\LibreOffice\program\soffice.com",
        @"C:\Program Files\LibreOffice\program\soffice.exe",
        @"C:\Program Files (x86)\LibreOffice\program\soffice.com",
        @"C:\Program Files (x86)\LibreOffice\program\soffice.exe"
    };

    private readonly string _dataRoot;
    private readonly string _jobRoot;
    private readonly string _profileRoot;
    private readonly string _officeEnginePath;

    public DocumentConversionService(IWebHostEnvironment environment)
    {
        _dataRoot = Path.Combine(environment.ContentRootPath, "App_Data");
        _jobRoot = Path.Combine(_dataRoot, "jobs");
        _profileRoot = Path.Combine(_dataRoot, "lo-profile");
        _officeEnginePath = ResolveLibreOfficePath();

        Directory.CreateDirectory(_jobRoot);
        Directory.CreateDirectory(_profileRoot);
    }

    public IReadOnlyCollection<string> SupportedExtensions { get; } = new[]
    {
        ".doc", ".docx", ".fodt", ".htm", ".html", ".odt", ".ott", ".pdf",
        ".ppt", ".pptx", ".rtf", ".sdw", ".sxw", ".text", ".txt", ".wps",
        ".xls", ".xlsx", ".ods", ".odp"
    };

    public string OfficeEngineDisplayName => "LibreOffice Headless + Windows OCR";

    public string JobOutputRoot => _jobRoot;

    public async Task<ConversionResult> ConvertAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !SupportedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnsupportedDocumentException($"目前不支援 {extension} 格式。請改用 doc/docx/odt/txt/pdf/ppt/pptx/rtf/xls/xlsx 等主流文件。");
        }

        var jobId = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..23];
        var jobDirectory = Path.Combine(_jobRoot, jobId);
        var inputDirectory = Path.Combine(jobDirectory, "input");
        var outputDirectory = Path.Combine(jobDirectory, "output");
        var intermediateDirectory = Path.Combine(jobDirectory, "intermediate");

        Directory.CreateDirectory(inputDirectory);
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(intermediateDirectory);

        var safeOriginalName = SanitizeFileName(file.FileName);
        var inputPath = Path.Combine(inputDirectory, safeOriginalName);

        await using (var stream = File.Create(inputPath))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        IReadOnlyList<string> warnings;
        if (IsPdf(extension))
        {
            warnings = await RenderPdfDocumentAsHtmlAsync(inputPath, outputDirectory, safeOriginalName, cancellationToken);
        }
        else if (IsPresentation(extension))
        {
            var pdfLog = await RunLibreOfficeAsync(inputPath, intermediateDirectory, "pdf", cancellationToken);
            var pdfPath = Directory.GetFiles(intermediateDirectory, "*.pdf", SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (pdfPath is null)
            {
                throw new DocumentConversionException(BuildFailureMessage(pdfLog));
            }

            warnings = await RenderPdfDocumentAsHtmlAsync(pdfPath, outputDirectory, safeOriginalName, cancellationToken, GetWarnings(pdfLog));
        }
        else
        {
            var conversionLog = await RunLibreOfficeAsync(inputPath, outputDirectory, "html", cancellationToken);
            var sourceHtmlPath = Directory.GetFiles(outputDirectory, "*.html", SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (sourceHtmlPath is null)
            {
                throw new DocumentConversionException(BuildFailureMessage(conversionLog));
            }

            var finalHtmlPath = Path.Combine(outputDirectory, "index.html");
            if (!sourceHtmlPath.Equals(finalHtmlPath, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(finalHtmlPath))
                {
                    File.Delete(finalHtmlPath);
                }

                File.Move(sourceHtmlPath, finalHtmlPath);
            }

            await PostProcessHtmlAsync(finalHtmlPath, safeOriginalName, cancellationToken);
            warnings = GetWarnings(conversionLog);
        }

        var packageFolderName = $"{Path.GetFileNameWithoutExtension(safeOriginalName)}-html";
        var packageDirectory = Path.Combine(jobDirectory, packageFolderName);
        if (Directory.Exists(packageDirectory))
        {
            Directory.Delete(packageDirectory, recursive: true);
        }

        CopyDirectory(outputDirectory, packageDirectory);

        var archivePath = Path.Combine(jobDirectory, $"{packageFolderName}.zip");
        if (File.Exists(archivePath))
        {
            File.Delete(archivePath);
        }

        ZipFile.CreateFromDirectory(packageDirectory, archivePath, CompressionLevel.Fastest, includeBaseDirectory: true);

        return new ConversionResult(
            jobId,
            safeOriginalName,
            $"/jobs/{jobId}/output/index.html",
            $"/api/jobs/{jobId}/download",
            warnings);
    }

    public string? TryGetArchivePath(string jobId)
    {
        var jobDirectory = Path.Combine(_jobRoot, jobId);
        if (!Directory.Exists(jobDirectory))
        {
            return null;
        }

        return Directory.GetFiles(jobDirectory, "*.zip", SearchOption.TopDirectoryOnly).FirstOrDefault();
    }

    private async Task<IReadOnlyList<string>> RenderPdfDocumentAsHtmlAsync(
        string pdfPath,
        string outputDirectory,
        string originalFileName,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? inheritedWarnings = null)
    {
        var storageFile = await StorageFile.GetFileFromPathAsync(pdfPath);
        var pdfDocument = await PdfDocument.LoadFromFileAsync(storageFile);
        var ocrEngine = CreateOcrEngine();
        var warnings = new List<string>();

        if (inheritedWarnings is not null)
        {
            warnings.AddRange(inheritedWarnings);
        }

        if (ocrEngine is null)
        {
            warnings.Add("Windows OCR 無法啟用，已保留頁面影像，但不一定能提供可翻譯文字層。");
        }

        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"zh-Hant\" translate=\"yes\">");
        html.AppendLine("<head>");
        html.AppendLine("  <meta charset=\"utf-8\" />");
        html.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        html.AppendLine($"  <meta name=\"x-source-file\" content=\"{System.Net.WebUtility.HtmlEncode(originalFileName)}\" />");
        html.AppendLine("  <title>Converted Document</title>");
        html.AppendLine("  <style>");
        html.AppendLine("    :root { color-scheme: light only; }");
        html.AppendLine("    * { box-sizing: border-box; }");
        html.AppendLine("    body { margin: 0; font-family: 'Segoe UI', 'Aptos', sans-serif; background: #eef2f7; color: #111827; }");
        html.AppendLine("    main { width: min(1120px, calc(100vw - 32px)); margin: 0 auto; padding: 28px 0 60px; }");
        html.AppendLine("    .banner { margin-bottom: 24px; padding: 18px 20px; border-radius: 18px; background: #ffffff; box-shadow: 0 18px 40px rgba(15, 23, 42, 0.08); }");
        html.AppendLine("    .banner h1 { margin: 0 0 8px; font-size: clamp(1.6rem, 3vw, 2.2rem); }");
        html.AppendLine("    .banner p { margin: 0; line-height: 1.6; color: #475569; }");
        html.AppendLine("    .page { margin-bottom: 28px; padding: 18px; border-radius: 22px; background: white; box-shadow: 0 18px 40px rgba(15, 23, 42, 0.08); }");
        html.AppendLine("    .page h2 { margin: 0 0 14px; font-size: 0.95rem; letter-spacing: 0.08em; text-transform: uppercase; color: #64748b; }");
        html.AppendLine("    .page img { display: block; width: 100%; height: auto; border-radius: 14px; border: 1px solid #dbe2ea; background: white; }");
        html.AppendLine("    .ocr { margin-top: 16px; padding: 16px 18px; border-radius: 16px; background: #f8fafc; border: 1px solid #e2e8f0; }");
        html.AppendLine("    .ocr h3 { margin: 0 0 10px; font-size: 0.9rem; color: #334155; }");
        html.AppendLine("    .ocr pre { margin: 0; white-space: pre-wrap; word-break: break-word; font: 400 0.96rem/1.7 'Aptos', 'Segoe UI', sans-serif; color: #0f172a; }");
        html.AppendLine("    .ocr.empty { display: none; }");
        html.AppendLine("  </style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        html.AppendLine("  <main>");
        html.AppendLine("    <section class=\"banner\">");
        html.AppendLine($"      <h1>{System.Net.WebUtility.HtmlEncode(originalFileName)}</h1>");
        html.AppendLine("      <p>每頁已保留為原始版面影像，下方附上 OCR/文字層，方便 Chrome 自動翻譯直接讀取文字內容。</p>");
        html.AppendLine("    </section>");

        for (uint index = 0; index < pdfDocument.PageCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var page = pdfDocument.GetPage(index);
            var renderResult = await RenderPageAsync(page, cancellationToken);
            var imageName = $"page-{index + 1:D3}.png";
            var imagePath = Path.Combine(outputDirectory, imageName);
            await File.WriteAllBytesAsync(imagePath, renderResult.PngBytes, cancellationToken);

            string recognizedText;
            using (renderResult.BitmapStream)
            {
                recognizedText = ocrEngine is null
                    ? string.Empty
                    : await RecognizeTextAsync(ocrEngine, renderResult.BitmapStream, cancellationToken);
            }

            html.AppendLine("    <article class=\"page\">");
            html.AppendLine($"      <h2>Page {index + 1}</h2>");
            html.AppendLine($"      <img src=\"{imageName}\" alt=\"Page {index + 1}\" />");
            html.AppendLine($"      <section class=\"ocr{(string.IsNullOrWhiteSpace(recognizedText) ? " empty" : string.Empty)}\" translate=\"yes\">");
            html.AppendLine("        <h3>OCR Text Layer</h3>");
            html.AppendLine($"        <pre>{System.Net.WebUtility.HtmlEncode(recognizedText)}</pre>");
            html.AppendLine("      </section>");
            html.AppendLine("    </article>");
        }

        html.AppendLine("  </main>");
        html.AppendLine("</body>");
        html.AppendLine("</html>");

        await File.WriteAllTextAsync(Path.Combine(outputDirectory, "index.html"), html.ToString(), new UTF8Encoding(false), cancellationToken);
        return warnings.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<PageRenderResult> RenderPageAsync(PdfPage page, CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var scale = 1.7;
        var width = Math.Max(1, (uint)Math.Round(page.Size.Width * scale));
        var height = Math.Max(1, (uint)Math.Round(page.Size.Height * scale));

        await page.RenderToStreamAsync(stream, new PdfPageRenderOptions
        {
            DestinationWidth = width,
            DestinationHeight = height
        }).AsTask(cancellationToken);

        stream.Seek(0);
        byte[] bytes;
        using (var managed = stream.AsStreamForRead())
        using (var memory = new MemoryStream())
        {
            await managed.CopyToAsync(memory, cancellationToken);
            bytes = memory.ToArray();
        }

        var copyStream = new InMemoryRandomAccessStream();
        var dataWriter = new DataWriter(copyStream);
        dataWriter.WriteBytes(bytes);
        await dataWriter.StoreAsync().AsTask(cancellationToken);
        dataWriter.DetachStream();
        dataWriter.Dispose();

        copyStream.Seek(0);
        return new PageRenderResult(bytes, copyStream);
    }

    private static async Task<string> RecognizeTextAsync(OcrEngine ocrEngine, IRandomAccessStream bitmapStream, CancellationToken cancellationToken)
    {
        bitmapStream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(bitmapStream).AsTask(cancellationToken);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask(cancellationToken);
        var result = await ocrEngine.RecognizeAsync(softwareBitmap).AsTask(cancellationToken);

        var builder = new StringBuilder();
        foreach (var line in result.Lines)
        {
            if (!string.IsNullOrWhiteSpace(line.Text))
            {
                builder.AppendLine(line.Text.Trim());
            }
        }

        return builder.ToString().Trim();
    }

    private static OcrEngine? CreateOcrEngine()
    {
        foreach (var candidate in new[] { "zh-Hant", "zh-TW", "en-US", "ja-JP" })
        {
            var language = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(item => item.LanguageTag.Equals(candidate, StringComparison.OrdinalIgnoreCase));
            if (language is not null)
            {
                return OcrEngine.TryCreateFromLanguage(language);
            }
        }

        var fallbackLanguage = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
        return fallbackLanguage is null ? null : OcrEngine.TryCreateFromLanguage(fallbackLanguage);
    }

    private async Task<string> RunLibreOfficeAsync(string inputPath, string outputDirectory, string targetFormat, CancellationToken cancellationToken)
    {
        var profileUri = new Uri(_profileRoot.EndsWith(Path.DirectorySeparatorChar) ? _profileRoot : _profileRoot + Path.DirectorySeparatorChar).AbsoluteUri;
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = _officeEnginePath,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.StartInfo.ArgumentList.Add($"-env:UserInstallation={profileUri}");
        process.StartInfo.ArgumentList.Add("--headless");
        process.StartInfo.ArgumentList.Add("--invisible");
        process.StartInfo.ArgumentList.Add("--nodefault");
        process.StartInfo.ArgumentList.Add("--nologo");
        process.StartInfo.ArgumentList.Add("--nolockcheck");
        process.StartInfo.ArgumentList.Add("--norestore");
        process.StartInfo.ArgumentList.Add("--convert-to");
        process.StartInfo.ArgumentList.Add(targetFormat);
        process.StartInfo.ArgumentList.Add("--outdir");
        process.StartInfo.ArgumentList.Add(outputDirectory);
        process.StartInfo.ArgumentList.Add(inputPath);

        var outputBuilder = new StringBuilder();

        process.OutputDataReceived += (_, args) =>
        {
            if (!string.IsNullOrWhiteSpace(args.Data))
            {
                outputBuilder.AppendLine(args.Data);
            }
        };

        process.ErrorDataReceived += (_, args) =>
        {
            if (!string.IsNullOrWhiteSpace(args.Data))
            {
                outputBuilder.AppendLine(args.Data);
            }
        };

        if (!process.Start())
        {
            throw new DocumentConversionException("無法啟動 LibreOffice 轉檔程序。");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ConversionTimeoutMs);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKillProcess(process);
            throw new DocumentConversionException("文件轉換逾時。請先確認檔案不是掃描版大 PDF，或改用較小的文件重試。");
        }

        var log = outputBuilder.ToString();
        var outputCreated = Directory.EnumerateFiles(outputDirectory, $"*.{targetFormat}", SearchOption.TopDirectoryOnly).Any();

        if (process.ExitCode != 0 && !outputCreated)
        {
            throw new DocumentConversionException(BuildFailureMessage(log));
        }

        return log;
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private static async Task PostProcessHtmlAsync(string htmlPath, string originalFileName, CancellationToken cancellationToken)
    {
        var html = await File.ReadAllTextAsync(htmlPath, cancellationToken);

        html = Regex.Replace(html, "<html(.*?)>", match =>
        {
            var attributes = match.Groups[1].Value;
            if (!attributes.Contains("translate=", StringComparison.OrdinalIgnoreCase))
            {
                attributes += " translate=\"yes\"";
            }

            return $"<html{attributes}>";
        }, RegexOptions.IgnoreCase | RegexOptions.Singleline);

        html = InjectIntoHead(html, $@"
<meta name=""viewport"" content=""width=device-width, initial-scale=1""/>
<meta name=""color-scheme"" content=""light only""/>
<meta name=""x-source-file"" content=""{System.Net.WebUtility.HtmlEncode(originalFileName)}""/>
<style>
html {{ overflow-x: auto; }}
body {{ -webkit-font-smoothing: antialiased; text-rendering: optimizeLegibility; }}
img, svg, canvas {{ max-width: 100%; }}
</style>");

        html = html.Replace(" translate=\"no\"", string.Empty, StringComparison.OrdinalIgnoreCase);
        html = html.Replace("class=\"notranslate\"", string.Empty, StringComparison.OrdinalIgnoreCase);

        await File.WriteAllTextAsync(htmlPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
    }

    private static string InjectIntoHead(string html, string block)
    {
        const string headClose = "</head>";
        var index = html.IndexOf(headClose, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return html;
        }

        return html.Insert(index, $"{Environment.NewLine}{block}{Environment.NewLine}");
    }

    private static IReadOnlyList<string> GetWarnings(string conversionLog)
    {
        if (string.IsNullOrWhiteSpace(conversionLog))
        {
            return Array.Empty<string>();
        }

        return conversionLog
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line =>
                !line.Contains("using filter", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("->", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("Overwriting", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("Document is empty", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("platform independent libraries", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(line, "^", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToArray();
    }

    private static string BuildFailureMessage(string log)
    {
        if (string.IsNullOrWhiteSpace(log))
        {
            return "轉檔失敗，LibreOffice 沒有回傳可讀錯誤訊息。";
        }

        var lines = log.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var summary = string.Join(" | ", lines.Take(4));
        return $"轉檔失敗。LibreOffice 訊息: {summary}";
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.GetDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relativePath));
        }

        foreach (var file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, file);
            var destinationPath = Path.Combine(destinationDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.Copy(file, destinationPath, overwrite: true);
        }
    }

    private static bool IsPdf(string extension) => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    private static bool IsPresentation(string extension) =>
        extension.Equals(".ppt", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".pptx", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".odp", StringComparison.OrdinalIgnoreCase);

    private static string SanitizeFileName(string fileName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(fileName.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
    }

    private string ResolveLibreOfficePath()
    {
        foreach (var path in KnownLibreOfficePaths)
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new DocumentConversionException("找不到 LibreOffice。請先安裝 LibreOffice，或把 soffice 放到常見安裝路徑。");
    }

    private sealed record PageRenderResult(byte[] PngBytes, IRandomAccessStream BitmapStream);
}

public sealed record ConversionResult(
    string JobId,
    string FileName,
    string PreviewUrl,
    string DownloadUrl,
    IReadOnlyList<string> Warnings);

public sealed class UnsupportedDocumentException : Exception
{
    public UnsupportedDocumentException(string message) : base(message)
    {
    }
}

public sealed class DocumentConversionException : Exception
{
    public DocumentConversionException(string message) : base(message)
    {
    }
}
