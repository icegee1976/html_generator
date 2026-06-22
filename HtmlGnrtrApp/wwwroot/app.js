const ui = {
  pickFileBtn: document.getElementById("pickFileBtn"),
  fileInput: document.getElementById("fileInput"),
  uploadForm: document.getElementById("uploadForm"),
  selectedFileLabel: document.getElementById("selectedFileLabel"),
  statusText: document.getElementById("statusText"),
  formatsLabel: document.getElementById("formatsLabel"),
  previewTitle: document.getElementById("previewTitle"),
  previewFrame: document.getElementById("previewFrame"),
  downloadLink: document.getElementById("downloadLink"),
  warningsBox: document.getElementById("warningsBox"),
};

ui.pickFileBtn.addEventListener("click", () => ui.fileInput.click());
ui.fileInput.addEventListener("change", syncSelectedFile);
ui.uploadForm.addEventListener("submit", handleSubmit);

["dragenter", "dragover"].forEach((eventName) => {
  ui.uploadForm.addEventListener(eventName, (event) => {
    event.preventDefault();
    ui.uploadForm.classList.add("dragover");
  });
});

["dragleave", "drop"].forEach((eventName) => {
  ui.uploadForm.addEventListener(eventName, (event) => {
    event.preventDefault();
    ui.uploadForm.classList.remove("dragover");
  });
});

ui.uploadForm.addEventListener("drop", (event) => {
  if (event.dataTransfer?.files?.length) {
    ui.fileInput.files = event.dataTransfer.files;
    syncSelectedFile();
  }
});

loadFormats();

function syncSelectedFile() {
  const file = ui.fileInput.files?.[0];
  ui.selectedFileLabel.textContent = file
    ? `${file.name} · ${(file.size / 1024 / 1024).toFixed(2)} MB`
    : "尚未選擇文件";
}

async function loadFormats() {
  try {
    const response = await fetch("/api/formats");
    const data = await response.json();
    ui.formatsLabel.textContent = data.formats.join(", ");
  } catch {
    ui.formatsLabel.textContent = "無法讀取支援格式";
  }
}

async function handleSubmit(event) {
  event.preventDefault();

  const file = ui.fileInput.files?.[0];
  if (!file) {
    setStatus("請先選擇文件。");
    return;
  }

  setWarnings([]);
  setStatus(`正在轉換 ${file.name}，請稍候…`);

  const formData = new FormData();
  formData.append("file", file);

  try {
    const response = await fetch("/api/convert", {
      method: "POST",
      body: formData,
    });

    const data = await response.json();
    if (!response.ok) {
      throw new Error(data.error || data.detail || "轉換失敗");
    }

    ui.previewFrame.src = data.previewUrl;
    ui.previewTitle.textContent = `${data.fileName} 已完成轉換，可以直接用 Chrome 預覽與翻譯。`;
    ui.downloadLink.hidden = false;
    ui.downloadLink.classList.remove("muted");
    ui.downloadLink.href = data.downloadUrl;
    setStatus("轉換完成。若要使用 Chrome 自動翻譯，請在預覽頁面使用瀏覽器翻譯功能。");
    setWarnings(data.warnings || []);
    document.getElementById("preview").scrollIntoView({ behavior: "smooth", block: "start" });
  } catch (error) {
    setStatus(error.message);
  }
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
  return value
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}
