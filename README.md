# HTML Generator

Local ASP.NET Core document-to-HTML converter for Chrome-friendly reading and translation.

The app converts common document formats to HTML, keeps layout where possible, and preserves real text so Chrome auto-translate can work without flattening everything into images.

## Features

- Converts `doc`, `docx`, `txt`, `rtf`, `odt`, `pdf`, `ppt`, and `pptx`
- Uses LibreOffice headless for Office document conversion
- Renders PDF and presentation pages as images with an OCR text layer for translation
- Provides preview URLs and downloadable ZIP packages
- Keeps downloaded HTML packages inside a same-named folder when extracted
- Supports multiple queued files from the browser UI
- Allows installed Windows OCR language selection and optional page ranges for PDF/presentation conversion
- Provides a single-file HTML download with local assets embedded for easier sharing

## Requirements

- Windows
- .NET 9 SDK
- LibreOffice installed in a standard Windows path
- Windows OCR language packs for OCR text extraction

## Start

From the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File .\start.ps1
```

The app starts at `http://localhost:5166` by default.

More detailed notes are in `HtmlGnrtrApp/README.md`.

Market comparison notes are in `docs/market-research.md`.
