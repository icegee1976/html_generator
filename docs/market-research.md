# Market Research Notes

Research date: 2026-06-22

## Comparable Tools

| Tool | Type | Relevant capabilities | Notes for HTML GNRTR |
| --- | --- | --- | --- |
| CloudConvert | Closed SaaS/API | 200+ formats, advanced options, async jobs, storage integrations, chained workflows | Keep the local app simple, but borrow the idea of explicit output modes and queue-style results. |
| CloudConvert PDF OCR | Closed SaaS | Adds an OCR text layer without altering the existing PDF content | The current page image + OCR text layer is aligned with this; make OCR controls more explicit. |
| Zamzar API | Closed SaaS/API | Job flow: create conversion, wait, download, delete; supports remote/local sources | Batch queue and clear result states are worth copying in the UI. |
| Convertio API | Closed SaaS/API | OCR options include language selection and page ranges | Add OCR language selection and page-range conversion for PDF/presentation workflows. |
| Adobe Acrobat online converter | Closed SaaS | PDF export to Word, Excel, PowerPoint, HTML, RTF, text, and image formats; accessibility-compliant outputs | Keep HTML output browser-readable and emphasize usable text, not only screenshots. |
| Pandoc | Open source | `--embed-resources` produces standalone HTML with resources embedded as data URIs | Add a single-file HTML download next to the existing ZIP package. |
| Mammoth .NET | Open source | Produces clean semantic HTML from DOCX rather than exact visual styling | Keep as a future optional mode; current priority remains layout preservation. |
| ONLYOFFICE Conversion API | Open source/commercial ecosystem | Broad document conversion matrix including HTML and Office formats | Current format surface is reasonable; broadening formats should be demand-driven. |

## Implemented From This Pass

- Batch-friendly UI queue for multiple uploaded files.
- OCR language selector based on installed Windows OCR languages.
- Optional page range for PDF and presentation conversion, using `1-3,7,10` syntax.
- Single-file HTML download with local relative assets embedded as `data:` URIs.
- Cleaner operational UI with readable Traditional Chinese copy.

## Deferred

- Cloud storage integrations: not useful for the local-first privacy boundary.
- Webhooks/callbacks: not needed until conversion becomes a background service.
- Semantic DOCX mode using Mammoth: useful later as a second output profile, but it would trade layout fidelity for cleaner HTML.
- Accessibility-compliant PDF export parity with Adobe Acrobat: valuable but much larger in scope than this local HTML converter.

## Sources

- CloudConvert File Conversion API: https://cloudconvert.com/apis/file-conversion
- CloudConvert PDF OCR: https://cloudconvert.com/pdf-ocr
- Zamzar API documentation: https://developers.zamzar.com/docs
- Convertio API documentation: https://developers.convertio.co/api/docs/
- Adobe Acrobat online PDF converter: https://www.adobe.com/acrobat/online/convert-pdf.html
- Pandoc User's Guide: https://pandoc.org/MANUAL.html
- Mammoth .NET: https://github.com/mwilliamson/dotnet-mammoth
- ONLYOFFICE conversion tables: https://api.onlyoffice.com/docs/docs-api/additional-api/conversion-api/conversion-tables/
