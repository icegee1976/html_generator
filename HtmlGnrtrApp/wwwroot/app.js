const ui = {
  pickFileBtn: document.getElementById("pickFileBtn"),
  clearBtn: document.getElementById("clearBtn"),
  fileInput: document.getElementById("fileInput"),
  uploadForm: document.getElementById("uploadForm"),
  dropzone: document.getElementById("dropzone"),
  selectedFileLabel: document.getElementById("selectedFileLabel"),
  statusText: document.getElementById("statusText"),
  formatsLabel: document.getElementById("formatsLabel"),
  engineLabel: document.getElementById("engineLabel"),
  uploadLimitLabel: document.getElementById("uploadLimitLabel"),
  ocrLanguageSelect: document.getElementById("ocrLanguageSelect"),
  pageRangeInput: document.getElementById("pageRangeInput"),
  resultsList: document.getElementById("resultsList"),
  previewTitle: document.getElementById("previewTitle"),
  previewFrame: document.getElementById("previewFrame"),
  downloadZipLink: document.getElementById("downloadZipLink"),
  downloadSingleLink: document.getElementById("downloadSingleLink"),
  warningsBox: document.getElementById("warningsBox"),
};

const state = {
  results: [],
};

ui.pickFileBtn.addEventListener("click", () => ui.fileInput.click());
ui.fileInput.addEventListener("change", syncSelectedFiles);
ui.uploadForm.addEventListener("submit", handleSubmit);
ui.clearBtn.addEventListener("click", clearQueue);
ui.resultsList.addEventListener("click", handleResultAction);

["dragenter", "dragover"].forEach((eventName) => {
  ui.dropzone.addEventListener(eventName, (event) => {
    event.preventDefault();
    ui.dropzone.classList.add("dragover");
  });
});

["dragleave", "drop"].forEach((eventName) => {
  ui.dropzone.addEventListener(eventName, (event) => {
    event.preventDefault();
    ui.dropzone.classList.remove("dragover");
  });
});

ui.dropzone.addEventListener("drop", (event) => {
  if (event.dataTransfer?.files?.length) {
    ui.fileInput.files = event.dataTransfer.files;
    syncSelectedFiles();
  }
});

loadFormats();

function syncSelectedFiles() {
  const files = getSelectedFiles();
  if (!files.length) {
    ui.selectedFileLabel.textContent = "尚未選擇文件";
    return;
  }

  const totalMb = files.reduce((sum, file) => sum + file.size, 0) / 1024 / 1024;
  ui.selectedFileLabel.textContent = `${files.length} 個文件，合計 ${totalMb.toFixed(2)} MB`;
}

async function loadFormats() {
  try {
    const response = await fetch("/api/formats");
    const data = await response.json();
    ui.formatsLabel.innerHTML = data.formats.map((format) => `<span>${escapeHtml(format)}</span>`).join("");
    ui.engineLabel.textContent = data.officeEngine || "LibreOffice Headless + Windows OCR";
    ui.uploadLimitLabel.textContent = `單檔 ${data.maxUploadMb || 200} MB`;

    const languages = data.ocrLanguages || [];
    ui.ocrLanguageSelect.innerHTML = [
      '<option value="auto">自動選擇</option>',
      ...languages.map((language) =>
        `<option value="${escapeHtml(language.languageTag)}">${escapeHtml(language.displayName)} (${escapeHtml(language.languageTag)})</option>`),
    ].join("");
  } catch {
    ui.formatsLabel.textContent = "無法讀取支援格式";
    ui.engineLabel.textContent = "轉換引擎未回應";
    ui.uploadLimitLabel.textContent = "上限未知";
  }
}

async function handleSubmit(event) {
  event.preventDefault();

  const files = getSelectedFiles();
  if (!files.length) {
    setStatus("請先選擇文件。");
    return;
  }

  state.results = files.map((file, index) => ({
    id: `${Date.now()}-${index}`,
    fileName: file.name,
    size: file.size,
    status: "queued",
  }));
  renderResults();
  setWarnings([]);

  for (let index = 0; index < files.length; index++) {
    const file = files[index];
    const result = state.results[index];
    result.status = "converting";
    setStatus(`正在轉換 ${index + 1} / ${files.length}：${file.name}`);
    renderResults();

    try {
      const data = await convertFile(file);
      Object.assign(result, {
        status: "done",
        jobId: data.jobId,
        fileName: data.fileName,
        previewUrl: data.previewUrl,
        downloadUrl: data.downloadUrl,
        singleHtmlUrl: data.singleHtmlUrl,
        warnings: data.warnings || [],
        pageCount: data.pageCount,
        renderedPageCount: data.renderedPageCount,
      });

      if (!ui.previewFrame.src) {
        showPreview(result.id);
      }
    } catch (error) {
      Object.assign(result, {
        status: "failed",
        error: error.message,
      });
    }

    renderResults();
  }

  const failed = state.results.filter((result) => result.status === "failed").length;
  setStatus(failed ? `完成，${failed} 個文件失敗。` : "全部轉換完成。");
}

async function convertFile(file) {
  const formData = new FormData();
  formData.append("file", file);
  formData.append("ocrLanguage", ui.ocrLanguageSelect.value);
  formData.append("pageRange", ui.pageRangeInput.value.trim());

  const response = await fetch("/api/convert", {
    method: "POST",
    body: formData,
  });

  const data = await response.json();
  if (!response.ok) {
    throw new Error(data.error || data.detail || "轉換失敗");
  }

  return data;
}

function renderResults() {
  if (!state.results.length) {
    ui.resultsList.className = "results-list empty";
    ui.resultsList.textContent = "尚無轉換結果";
    return;
  }

  ui.resultsList.className = "results-list";
  ui.resultsList.innerHTML = state.results.map(renderResult).join("");
}

function renderResult(result) {
  const statusLabel = {
    queued: "等待中",
    converting: "轉換中",
    done: "完成",
    failed: "失敗",
  }[result.status];

  const pageLabel = result.pageCount
    ? `<span>${result.renderedPageCount || result.pageCount} / ${result.pageCount} 頁</span>`
    : "";
  const warningLabel = result.warnings?.length
    ? `<span>${result.warnings.length} 則提醒</span>`
    : "";

  const actions = result.status === "done"
    ? `<button type="button" data-action="preview" data-id="${result.id}">預覽</button>
       <a href="${escapeHtml(result.downloadUrl)}">ZIP</a>
       <a href="${escapeHtml(result.singleHtmlUrl)}">單檔 HTML</a>`
    : "";

  const error = result.status === "failed"
    ? `<p class="result-error">${escapeHtml(result.error || "轉換失敗")}</p>`
    : "";

  return `<article class="result-item ${result.status}">
    <div>
      <strong>${escapeHtml(result.fileName)}</strong>
      <div class="result-meta">
        <span>${statusLabel}</span>
        <span>${(result.size / 1024 / 1024).toFixed(2)} MB</span>
        ${pageLabel}
        ${warningLabel}
      </div>
      ${error}
    </div>
    <div class="result-actions">${actions}</div>
  </article>`;
}

function handleResultAction(event) {
  const button = event.target.closest("[data-action='preview']");
  if (!button) {
    return;
  }

  showPreview(button.dataset.id);
}

function showPreview(id) {
  const result = state.results.find((item) => item.id === id);
  if (!result || result.status !== "done") {
    return;
  }

  ui.previewFrame.src = result.previewUrl;
  ui.previewTitle.textContent = result.fileName;
  ui.downloadZipLink.hidden = false;
  ui.downloadZipLink.classList.remove("muted");
  ui.downloadZipLink.href = result.downloadUrl;
  ui.downloadSingleLink.hidden = false;
  ui.downloadSingleLink.classList.remove("muted");
  ui.downloadSingleLink.href = result.singleHtmlUrl;
  setWarnings(result.warnings || []);
  document.getElementById("preview").scrollIntoView({ behavior: "smooth", block: "start" });
}

function clearQueue() {
  ui.fileInput.value = "";
  state.results = [];
  ui.previewFrame.removeAttribute("src");
  ui.previewTitle.textContent = "預覽";
  ui.downloadZipLink.hidden = true;
  ui.downloadSingleLink.hidden = true;
  ui.downloadZipLink.classList.add("muted");
  ui.downloadSingleLink.classList.add("muted");
  syncSelectedFiles();
  setWarnings([]);
  setStatus("等待文件");
  renderResults();
}

function getSelectedFiles() {
  return Array.from(ui.fileInput.files || []);
}

function setStatus(message) {
  ui.statusText.textContent = message;
}

function setWarnings(warnings) {
  if (!warnings.length) {
    ui.warningsBox.hidden = true;
    ui.warningsBox.innerHTML = "";
    return;
  }

  ui.warningsBox.hidden = false;
  ui.warningsBox.innerHTML = warnings
    .map((warning) => `<div>${escapeHtml(warning)}</div>`)
    .join("");
}

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}
