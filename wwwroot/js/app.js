const API = {
  resultado: "/api/validar/resultado",
  arquivo: "/api/validar/arquivo",
};

const state = {
  file: null,
  base64: null,
};

const $ = (id) => document.getElementById(id);

function fileToBase64(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(",")[1]);
    reader.onerror = () => reject(new Error("Não foi possível ler o arquivo."));
    reader.readAsDataURL(file);
  });
}

const HTML_ENTITIES = { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" };

function esc(s) {
  return s.replace(/[&<>"]/g, (c) => HTML_ENTITIES[c]);
}

async function readError(resp, fallback) {
  const body = await resp.json().catch(() => ({}));
  return body.erro || fallback;
}

async function postBase64(url, fallback) {
  const resp = await fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(state.base64),
  });
  if (!resp.ok) throw new Error(await readError(resp, fallback));
  return resp;
}

const EMPTY_AUTO = `<div class="okmsg">Nenhuma correção automática necessária.</div>`;
const EMPTY_MANUAL = `<div class="okmsg">✔ Nada a corrigir manualmente. O CSV corrigido já está pronto.</div>`;

function setupTheme() {
  const saved = localStorage.getItem("tema") || "dark";
  document.documentElement.setAttribute("data-theme", saved);
  $("themeToggle").addEventListener("click", () => {
    const atual = document.documentElement.getAttribute("data-theme");
    const novo = atual === "dark" ? "light" : "dark";
    document.documentElement.setAttribute("data-theme", novo);
    localStorage.setItem("tema", novo);
  });
}

function setupFilePicker() {
  const drop = $("drop");
  const input = $("file");

  drop.addEventListener("click", () => input.click());
  ["dragover", "dragenter"].forEach((e) =>
    drop.addEventListener(e, (ev) => { ev.preventDefault(); drop.classList.add("over"); }));
  ["dragleave", "drop"].forEach((e) =>
    drop.addEventListener(e, (ev) => { ev.preventDefault(); drop.classList.remove("over"); }));
  drop.addEventListener("drop", (ev) => {
    if (ev.dataTransfer.files.length) selectFile(ev.dataTransfer.files[0]);
  });
  input.addEventListener("change", () => {
    if (input.files.length) selectFile(input.files[0]);
  });
}

function selectFile(file) {
  state.file = file;
  $("fileInfo").textContent = `${file.name} — ${(file.size / 1024).toFixed(1)} KB`;
  $("go").disabled = false;
  $("msg").textContent = "";
}

function clearFile() {
  location.reload();
}

async function validate() {
  if (!state.file) return;

  const go = $("go");
  const goLbl = go.querySelector(".lbl");
  go.disabled = true;
  goLbl.textContent = "Validando...";
  $("msg").textContent = "";

  try {
    state.base64 = await fileToBase64(state.file);
    const resp = await postBase64(API.resultado, "Falha na validação.");
    render(await resp.json());
  } catch (err) {
    $("msg").textContent = err.message;
  } finally {
    go.disabled = false;
    goLbl.textContent = "Validar";
  }
}

function render(result) {
  $("result").classList.remove("hidden");
  $("filemeta").textContent = `${state.file.name} — ${result.recordCount} linhas de dados — ${result.encoding}`;

  $("cAuto").textContent = result.auto.length;
  $("cManual").textContent = result.manual.length;

  $("accAuto").innerHTML = result.auto.length
    ? groupByLine(result.auto, "ok")
    : EMPTY_AUTO;

  $("accManual").innerHTML = result.manual.length
    ? groupByLine(result.manual, null)
    : EMPTY_MANUAL;

  $("accAutoWrap").classList.remove("open");
  $("accManualWrap").classList.remove("open");
}

function groupByLine(items, forceClass) {
  const byLine = {};
  for (const item of items) (byLine[item.line] ??= []).push(item);

  return Object.keys(byLine).map(Number).sort((a, b) => a - b).map((line) => `
    <div class="lineGroup">
      <div class="lineNo">Linha ${line}</div>
      ${byLine[line].map((item) => {
        const cls = forceClass || item.sev;
        const tag = forceClass ? "" : `<span class="tag ${item.sev}">${item.sev}</span>`;
        return `<div class="item ${cls}">${tag}${esc(item.description)}</div>`;
      }).join("")}
    </div>`).join("");
}

function setupAccordions() {
  document.querySelectorAll(".accHead").forEach((head) =>
    head.addEventListener("click", () => head.parentElement.classList.toggle("open")));
}

async function downloadCorrected() {
  if (!state.base64) return;

  const btn = $("download");
  const label = btn.textContent;
  btn.disabled = true;
  btn.textContent = "Baixando...";

  try {
    const resp = await postBase64(API.arquivo, "Falha ao gerar o arquivo.");
    const blob = await resp.blob();
    const base = state.file.name.replace(/\.csv$/i, "");
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = `${base}.corrigido.csv`;
    link.click();
    URL.revokeObjectURL(link.href);
  } catch (err) {
    $("msg").textContent = err.message;
  } finally {
    btn.disabled = false;
    btn.textContent = label;
  }
}

setupTheme();
setupFilePicker();
setupAccordions();
$("go").addEventListener("click", validate);
$("clear").addEventListener("click", clearFile);
$("download").addEventListener("click", downloadCorrected);
