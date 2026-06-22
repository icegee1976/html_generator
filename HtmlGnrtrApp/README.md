# HTML GNRTR

本機文件轉 HTML 工具，目標是把常見文件轉成適合 Chrome 閱讀與翻譯的 HTML。

## 核心能力

- 支援 `doc`, `docx`, `txt`, `rtf`, `odt`, `pdf`, `ppt`, `pptx`
- 一般 Office 文件走 LibreOffice HTML 匯出，優先保留表格、圖片、段落樣式與頁面結構
- `pdf/ppt/pptx` 會改走「頁面影像 + OCR 文字層」HTML，保住版面與圖片，也讓 Chrome 可以翻譯下面的文字層
- 掃描型 PDF 會嘗試使用 Windows OCR 擷取文字；若 OCR 不可用，仍會保留頁面影像預覽
- 可選擇已安裝的 Windows OCR 語言，PDF/簡報也可輸入頁碼範圍，例如 `1-3,7,10`
- 每次轉換都會提供可直接預覽的 HTML、打包下載的 ZIP，以及資源內嵌的單檔 HTML
- 前端支援一次選多個文件，依序轉換並顯示佇列結果

## 快速啟動

直接雙擊專案根目錄的 `start.ps1` 即可。

若 PowerShell 擋住腳本執行，可在專案根目錄手動執行：

```powershell
powershell -ExecutionPolicy Bypass -File .\start.ps1
```

預設會開啟 `http://localhost:5166`。

## 手動執行

```powershell
cd .\HtmlGnrtrApp
$repoRoot = Split-Path -Parent (Get-Location)
$env:DOTNET_CLI_HOME=Join-Path $repoRoot '.dotnet-home'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
$env:NUGET_PACKAGES=Join-Path $repoRoot '.nuget\packages'
$env:APPDATA=Join-Path $repoRoot '.appdata'
$env:LOCALAPPDATA=Join-Path $repoRoot '.localappdata'
$env:HOME=Join-Path $repoRoot '.home'
dotnet restore -p:RestoreConfigFile=(Join-Path $repoRoot 'HtmlGnrtrApp\NuGet.Config') .\HtmlGnrtrApp.csproj
dotnet run --project .\HtmlGnrtrApp.csproj
```

## 注意事項

- OCR 會優先使用 Windows 內建 OCR；辨識品質仍受掃描清晰度、字體與語言影響。
- 掃描 PDF 的頁面影像會完整保留，但翻譯品質取決於 OCR 的文字擷取結果。
- 轉換後的資產會輸出到 `HtmlGnrtrApp\App_Data\jobs\<job-id>\output\`。
- 單檔 HTML 會將本次輸出資料夾內的相對圖片資源內嵌，不會讀取輸出資料夾外的檔案。
