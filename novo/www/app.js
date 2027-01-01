"use strict";
const $ = s => document.querySelector(s);
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const bridge = window.chrome && window.chrome.webview ? window.chrome.webview : null;
function send(cmd, data) { if (bridge) bridge.postMessage(Object.assign({cmd}, data || {})); }

// Dados de demonstração (só fora do app, para conferir o visual):
// nomes/versões reais do catálogo, sem nenhum dado inventado de hardware.
const SAMPLE = {
  appVersion: "3.3.2", connected: true, lastCheck: "01/01/2027 15:03", generalStatus: "Tudo atualizado!",
  config: {scanSteamOnStartup:true,checkCatalogOnStartup:true,confirmBeforeInstallOrRemove:true,showTechnicalLogOnError:true,checkAppUpdateOnStartup:true,notifyTranslationUpdates:true,automaticBackup:true},
  games: [
    ["alice-madness-returns-ptbr","Alice: Madness Returns","1.0.0","19680","available",false],
    ["bioshock-2-remastered-ptbr","BioShock 2 Remastered","1.1.0","409720","notfound",true],
    ["bioshock-remastered-ptbr","BioShock Remastered","1.1.0","409710","notfound",false],
    ["bully-scholarship-edition-ptbr","Bully: Scholarship Edition","1.0.0","12200","notfound",false],
    ["vampire-survivors","Vampire Survivors","","1794680","installed",true],
    ["metro-2033-redux-ptbr","Metro 2033 Redux","1.0.0","","notfound",false],
    ["metro-last-light-ptbr","Metro: Last Light Complete Edition","1.1.0","43160","available",true],
    ["need-for-speed-most-wanted-2012-ptbr","Need for Speed Most Wanted (2012)","1.1.0","1262560","notfound",false],
    ["crash-bandicoot-n-sane-trilogy-ptbr","Crash Bandicoot N. Sane Trilogy","1.0.0","731490","notfound",false],
    ["lego-harry-potter-years-1-4-ptbr","LEGO Harry Potter: Years 1-4","1.0.0","21130","notfound",false],
    ["lucius-ptbr","Lucius","1.0.0","218640","notfound",false],
    ["lucius-ii-ptbr","Lucius II","1.0.0","296830","notfound",false],
    ["lucius-iii-ptbr","Lucius III","1.0.0","513290","notfound",false],
    ["lucidity-ptbr","Lucidity","1.0.0","32410","notfound",false],
    ["resident-evil-0-ptbr","Resident Evil 0","1.0.0","339340","notfound",false],
    ["resident-evil-hd-remaster-ptbr","Resident Evil HD Remaster","1.0.0","304240","notfound",false],
    ["stories-untold-ptbr","Stories Untold","1.0.0","558420","notfound",false],
    ["the-survey-ptbr","The Survey","1.1","547910","notfound",false]
  ].map(([id,game,version,steamAppId,state,hasMods]) => ({
    id, game, version, steamAppId, state, hasTranslation: id !== "vampire-survivors",
    description: id === "alice-madness-returns-ptbr"
      ? "Tradução PT-BR com menus, opções, avisos, textos de jogo e legendas de diálogos; inclui os pacotes de localização CookedPC necessários para as legendas e a fonte com suporte aos caracteres acentuados."
      : "Tradução em português brasileiro, com backup e restauração seguros.",
    changelog: id === "alice-madness-returns-ptbr"
      ? ["Menus, opções, avisos e textos de jogo em português","Legendas de diálogos traduzidas, com fonte para os acentos","Pacote modular com instalação e backup automáticos","Verificação SHA-256 dos arquivos","Restauração segura dos arquivos originais"]
      : [],
    releaseUrl: "https://github.com/GabrielMichell", gamePath: state === "notfound" ? "" : "C:\\Program Files (x86)\\Steam\\steamapps\\common\\" + game,
    installedVersion: state === "installed" ? version : "", sizeBytes: 0,
    mods: id === "vampire-survivors" ? [
      {id:"vampire-conforto",name:"Vampire Conforto",version:"1.0.0",status:"current",icon:"assets/mod-conforto.png",
       description:"Menu de conforto no F1 dentro da partida, já com o Sem Limite incluso: telas que pulam sozinhas, canto limpo com 20 armas e 20 passivas, XP/ouro ajustáveis e automático nas teclas. O controle é só o F1. Atenção: na primeira vez, o jogo pode demorar para abrir. O mod ainda está em desenvolvimento e pode ter bugs e queda de desempenho.",
       changelog:["Menu completo no F1, sem câmera longe — já inclui o Sem Limite","Telas da partida pulam sozinhas com o automático ligado","Backup automático antes de instalar ou atualizar","Na primeira vez, o jogo pode demorar para abrir","Mod em desenvolvimento: pode ter bugs e queda de desempenho"]},
      {id:"vampire-liberar-tudo",name:"Vampire Liberar Tudo",version:"0.1.18",status:"current",icon:"assets/mod-liberar-tudo.png",
       description:"Libera personagens, armas e conquistas do jogo: entre na tela de Segredos e aperte F11. O Hub faz backup do save antes de instalar.",
       changelog:["F11 na tela de Segredos libera tudo de uma vez","Backup do save antes de instalar","Desinstalar pelo Hub volta o jogo ao normal"]}
    ] : id === "metro-last-light-ptbr" ? [
      {id:"metro-last-light-patch-anti-travamento",name:"Patch Anti-Travamento",version:"0.1.0",status:"none",icon:"assets/mod-metro-anti-travamento.png",
       description:"Corrige o congelamento na conversa dos refugiados no capítulo Bandits, que trava o jogo e quase trava o PC. Liga o V-Sync na configuração do jogo, com backup. Não mexe nos arquivos do jogo nem na tradução — instala junto com ela ou sozinho.",
       changelog:["Primeira versão: corrige o congelamento no capítulo Bandits ligando o V-Sync","Backup automático da configuração antes de aplicar","Desinstalar volta o V-Sync para como estava, sem mexer na tradução"]}
    ] : [],
    modsSoon: hasMods && id !== "vampire-survivors" && id !== "metro-last-light-ptbr"
  }))
};

let state = SAMPLE;
let selectedId = "alice-madness-returns-ptbr";
let filter = "todos", search = "", tab = "traducao", aboutTab = "geral", view = "biblioteca";
let selectedMods = {}; // gameId -> Set(modId)
let selectedTranslation = {}; // gameId -> bool (marcar/desmarcar a tradução)
const GENRES = {"alice-madness-returns-ptbr":"Ação • Aventura • Terror Psicológico"};

const game = () => state.games.find(g => g.id === selectedId) || state.games[0];
const isInstalled = g => g.state === "installed" || g.state === "update" || g.state === "verify";
const stateLabel = g => ({installed:"Instalado",update:"Atualização disponível",verify:"Verificar",available:"Não instalado",notfound:"Não instalado"})[g.state] || "Não instalado";
const coverUrl = g => g.id === "lucidity-ptbr" ? "assets/cover-lucidity.jpg" : g.portraitUrl || (g.steamAppId ? `https://cdn.cloudflare.steamstatic.com/steam/apps/${g.steamAppId}/library_600x900_2x.jpg` : "assets/app-logo.png");
const coverFallback = g => g.steamAppId ? `https://cdn.cloudflare.steamstatic.com/steam/apps/${g.steamAppId}/header.jpg` : "assets/app-logo.png";
const bannerUrl = g => g.id === "lucidity-ptbr" ? "assets/banner-lucidity.jpg" : g.bannerUrl || (g.id === "alice-madness-returns-ptbr" ? "assets/banner-alice.jpg"
  : g.steamAppId ? `https://cdn.cloudflare.steamstatic.com/steam/apps/${g.steamAppId}/library_hero.jpg` : "assets/banner-alice.jpg");
const fmtSize = b => !b ? "—" : b >= 1048576 ? (b/1048576).toFixed(1).replace(".",",") + " MB" : Math.max(1,Math.round(b/1024)) + " KB";

function toast(msg) {
  const t = $("#toast"); t.textContent = msg; t.classList.remove("hidden");
  clearTimeout(t._h); t._h = setTimeout(() => t.classList.add("hidden"), 4200);
}
let modalResolve = null;
function confirmModal(title, msg, okText) {
  if (state.config && state.config.confirmBeforeInstallOrRemove === false) return Promise.resolve(true);
  $("#modalTitle").textContent = title; $("#modalMsg").textContent = msg;
  $("#modalOk").textContent = okText || "Confirmar";
  $("#modalOverlay").classList.remove("hidden");
  return new Promise(r => modalResolve = r);
}
$("#modalOk").onclick = () => { $("#modalOverlay").classList.add("hidden"); modalResolve && modalResolve(true); };
$("#modalCancel").onclick = () => { $("#modalOverlay").classList.add("hidden"); modalResolve && modalResolve(false); };
let choiceResolve = null;
function choiceModal(title, msg, okText, extraText) {
  $("#modalTitle").textContent = title; $("#modalMsg").textContent = msg;
  $("#modalOk").textContent = okText;
  const extra = $("#modalExtra"); extra.textContent = extraText; extra.classList.remove("hidden");
  $("#modalOverlay").classList.remove("hidden");
  return new Promise(r => choiceResolve = r);
}
function closeChoice(value) {
  $("#modalOverlay").classList.add("hidden"); $("#modalExtra").classList.add("hidden");
  if (choiceResolve) { const r = choiceResolve; choiceResolve = null; r(value); }
}
$("#modalExtra").onclick = () => closeChoice("extra");
// Reaproveita OK/Cancelar quando o modal de escolha está aberto.
const _modalOk = $("#modalOk").onclick, _modalCancel = $("#modalCancel").onclick;
$("#modalOk").onclick = () => choiceResolve ? closeChoice("ok") : _modalOk();
$("#modalCancel").onclick = () => choiceResolve ? closeChoice("cancel") : _modalCancel();
async function warnGameNotFound(g) {
  const choice = await choiceModal("Jogo não encontrado",
    `Esse jogo não foi encontrado no teu PC. Instala ele pela Steam primeiro, ou aponta a pasta se já tiver instalado.`,
    "Já tenho instalado, localizar pasta", "Abrir na Steam");
  if (choice === "extra") {
    if (g.steamAppId) send("openSteam", {steamAppId: g.steamAppId});
    else toast("Este jogo não tem página da Steam no catálogo.");
  } else if (choice === "ok") send("locate", {gameId: g.id});
}

function counts() {
  const total = state.games.length;
  const installed = state.games.filter(isInstalled).length;
  const updates = state.games.filter(g => g.state === "update").length;
  const available = state.games.filter(g => g.state === "available").length;
  return {total, installed, updates, available, notInstalled: total - installed};
}
function renderFilters() {
  const c = counts();
  const labels = {todos:`Todos (${c.total})`, instalados:`Instalados (${c.installed})`,
    atualizaveis:`Atualizáveis (${c.updates})`, nao:`Não Instalados (${c.notInstalled})`};
  document.querySelectorAll("#filters button").forEach(b => {
    b.textContent = labels[b.dataset.filter];
    b.classList.toggle("active", b.dataset.filter === filter);
  });
  $("#gameCount").textContent = c.total + " jogos";
  $("#countGames").textContent = c.total;
  $("#countInstalled").textContent = c.installed;
  $("#countAvailable").textContent = c.available;
  $("#generalStatus").textContent = state.generalStatus || "Tudo atualizado!";
  $("#lastCheck").textContent = "Última verificação: " + (state.lastCheck || "—");
}
function visibleGames() {
  return state.games.filter(g => {
    if (filter === "instalados" && !isInstalled(g)) return false;
    if (filter === "atualizaveis" && g.state !== "update") return false;
    if (filter === "nao" && isInstalled(g)) return false;
    if (search && !g.game.toLowerCase().includes(search)) return false;
    return true;
  });
}
function renderList() {
  const list = $("#gameList");
  list.innerHTML = visibleGames().map(g => `
    <div class="game-card ${g.id === selectedId ? "selected" : ""}" data-id="${esc(g.id)}">
      <img class="game-cover" src="${esc(coverUrl(g))}" onerror="this.onerror=null;this.src='${esc(coverFallback(g))}'" alt="">
      <div class="game-info">
        <div class="game-top"><span class="game-name">${esc(g.game)}</span>
          ${g.id === selectedId ? '<span class="badge badge-selected">Selecionado</span>' : ""}
          <span class="game-ver">${g.version ? "v" + esc(g.version) : ""}</span></div>
        <div class="game-sub"><img src="assets/steam.png" alt="">Steam • ${g.hasTranslation ? "Tradução PT-BR" : "Mods"}</div>
        <div class="game-badges">
          <span class="badge badge-state ${g.state === "installed" ? "installed" : g.state === "update" || g.state === "verify" ? "update" : ""}">${stateLabel(g)}</span>
          ${g.hasTranslation
            ? `<span class="badge badge-avail">${g.state === "update" ? "Atualização Disponível" : isInstalled(g) ? "Tradução Instalada" : "Tradução Disponível"}</span>`
            : `<span class="badge badge-mods">${g.mods.length} MODS</span>`}
        </div>
      </div>
    </div>`).join("") || '<div class="empty-note">Nenhum jogo encontrado com esse filtro.</div>';
  list.querySelectorAll(".game-card").forEach(card => card.onclick = () => {
    selectedId = card.dataset.id; tab = "traducao"; renderAll();
  });
}
function translationSelection(g) {
  if (selectedTranslation[g.id] === undefined)
    selectedTranslation[g.id] = g.state !== "installed";
  return selectedTranslation[g.id];
}
function modSelection(g) {
  if (!selectedMods[g.id]) selectedMods[g.id] = new Set(g.mods.filter(m => m.available !== false && m.status !== "current").map(m => m.id));
  // Mod sem pacote publicado no GitHub nunca fica marcado para instalar.
  for (const id of [...selectedMods[g.id]]) {
    const m = g.mods.find(x => x.id === id);
    if (!m || m.available === false) selectedMods[g.id].delete(id);
  }
  return selectedMods[g.id];
}
function renderDetail() {
  const g = game(); if (!g) return;
  $("#bannerArt").src = bannerUrl(g);
  $("#bannerArt").style.objectPosition = g.id === "lucidity-ptbr" ? "center 32%" : "center";
  $("#bannerArt").onerror = e => { e.target.onerror = null; e.target.src = coverFallback(g); };
  const bc = $("#bannerCover"); bc.src = coverUrl(g);
  bc.onerror = () => { bc.onerror = null; bc.src = coverFallback(g); };
  $("#bannerTitle").textContent = g.game;
  $("#bannerGenre").textContent = GENRES[g.id] || (g.hasTranslation ? "Tradução PT-BR" : "Mods");
  $("#bannerVersion").textContent = g.hasTranslation ? `Tradução PT-BR • v${g.version}` : `${g.mods.length} mods disponíveis`;
  $("#bannerDesc").textContent = g.hasTranslation
    ? "Tradução em português, com backup e restauração seguros"
    : "Mods instaláveis separados ou juntos, com backup automático";
  const pill = $("#bannerStatus");
  pill.textContent = "● " + stateLabel(g);
  pill.className = "status-pill" + (g.state === "installed" ? " installed" : g.state === "update" || g.state === "verify" ? " update" : "");
  $("#locateBtn").classList.toggle("hidden", g.state !== "notfound");

  document.querySelectorAll("#tabs button").forEach(b => b.classList.toggle("active", b.dataset.tab === tab));
  $("#tabTraducao").classList.toggle("hidden", tab !== "traducao");
  $("#tabPanel").classList.toggle("hidden", tab === "traducao");
  if (tab !== "traducao") { renderTabPanel(g); return; }

  // Cartão tradução / mods
  const tc = $("#translationCard");
  if (g.hasTranslation) {
    tc.innerHTML = `<h3>PACOTE DE TRADUÇÃO PT-BR <span class="recommended">RECOMENDADO • v${esc(g.version)} ${g.state === "update" ? "Atualização" : "Disponível"}</span></h3>
      <p>Textos, menus, opções, avisos e legendas de diálogos em português brasileiro.</p>
      <div class="chips"><span class="chip">Menus Traduzidos</span><span class="chip">Legendas PT-BR</span><span class="chip">Interface Completa</span><span class="chip">Verificado</span></div>
      <div class="card-state ${g.state === "installed" ? "installed" : g.state === "update" ? "update" : ""}">${isInstalled(g) ? "Instalada" + (g.installedVersion ? " • v" + esc(g.installedVersion) : "") : "Não instalado"}</div>
      ${g.mods.length ? `<label class="pick-row"><input type="checkbox" id="pickTranslation" ${translationSelection(g) ? "checked" : ""}> Instalar a tradução <small>(desmarque para instalar só o mod)</small></label>` : ""}`;
    const pick = $("#pickTranslation");
    if (pick) pick.onchange = () => { selectedTranslation[g.id] = pick.checked; renderDetail(); };
  } else {
    const inst = g.mods.filter(m => m.status === "current").length;
    tc.innerHTML = `<h3>MODS DO JOGO <span class="recommended">${g.mods.length} MODS DISPONÍVEIS</span></h3>
      <p>${esc(g.description)}</p>
      <div class="card-state ${inst ? "installed" : ""}">${inst} de ${g.mods.length} mods instalados</div>`;
  }
  const sel = modSelection(g);
  $("#modsCard").innerHTML = `<div class="mods-card-inner"><div>
      <h3>MODS DISPONÍVEIS</h3>
      ${g.mods.length && g.mods.every(m => m.available === false)
        ? `<p>Mods indisponíveis por enquanto • <button class="explore" id="exploreMods">Ver mods</button></p>
           <p>Aguardando publicação no GitHub.<br>Quando sair, aparece aqui sozinho.</p>`
        : g.mods.length
        ? `<p>${sel.size} de ${g.mods.length} mods selecionados • <button class="explore" id="exploreMods">Escolher mods</button></p>
           <div class="card-state">${g.mods.filter(m => m.status === "current").length} instalado(s)</div>`
        : `<p>Mods • Em breve • <button class="explore" id="exploreMods">Explorar Mods</button></p>
           <p>Nenhum mod ativo ainda para<br><b>${esc(g.game)}</b></p>`}
    </div>
    <button class="mods-empty" id="exploreMods2">${(() => {
      const chosen = g.mods.filter(m => sel.has(m.id));
      return chosen.length
        ? `<span class="selected-mod-icons">${chosen.map(m => `<img src="${esc(m.icon || "assets/tab-mods.png")}" alt="">`).join("")}</span><span class="selected-mod-names">${chosen.map(m => esc(m.name)).join(" + ")}</span><span>Escolher mods</span>`
        : `<img src="assets/tab-mods.png" alt="">${g.mods.length ? "Escolher mods" : "Em breve • Explorar Mods"}`;
    })()}</button></div>`;
  const openMods = () => { tab = "mods"; renderDetail(); };
  const e1 = $("#exploreMods"), e2 = $("#exploreMods2");
  if (e1) e1.onclick = openMods; if (e2) e2.onclick = openMods;

  // Botão principal
  const btn = $("#installBtn");
  let main, sub, disabled = false;
  if (!g.hasTranslation) {
    main = sel.size ? `INSTALAR ${sel.size} MOD${sel.size > 1 ? "S" : ""}` : "ESCOLHER MODS";
    sub = "Instalação rápida e segura • Backup automático";
  } else if (g.state === "notfound") { main = "LOCALIZAR O JOGO PARA INSTALAR"; sub = "Aponte a pasta do jogo e a instalação continua em seguida"; }
  else if (g.mods.length && sel.size && !translationSelection(g)) {
    main = sel.size === 1 ? "INSTALAR SÓ O MOD" : `INSTALAR SÓ OS ${sel.size} MODS`;
    sub = "Sem mexer na tradução • Backup automático";
  } else if (g.mods.length && sel.size && translationSelection(g)) {
    main = g.state === "update" ? "ATUALIZAR TRADUÇÃO + MOD" : sel.size === 1 ? "INSTALAR TRADUÇÃO + MOD" : `INSTALAR TRADUÇÃO + ${sel.size} MODS`;
    sub = "Os dois juntos, cada um com seu backup";
  } else if (g.state === "installed") { main = "TRADUÇÃO ATUALIZADA ✓"; sub = "Você já está com a versão mais recente"; disabled = true; }
  else if (g.state === "update") { main = "ATUALIZAR A TRADUÇÃO"; sub = `Da v${g.installedVersion} para a v${g.version} • Backup automático`; }
  else if (g.state === "verify") { main = "VERIFICAR E REPARAR"; sub = "Confere os arquivos e reinstala o que faltar"; }
  else { main = g.mods.length ? "INSTALAR SÓ A TRADUÇÃO" : "INSTALAR A TRADUÇÃO"; sub = "Instalação rápida e segura • Backup automático"; }
  btn.disabled = disabled;
  btn.innerHTML = `<span class="inst-ico">⬇</span><span><span class="inst-main">${main}</span><span class="inst-sub">${sub}</span></span><span class="inst-arrow">→</span>`;

  // Verificar/Restaurar/Desinstalar coloridos só se o jogo está no PC;
  // sem o jogo, ficam apagados e desativados.
  const gameOnPc = g.state !== "notfound" || !!g.gamePath;
  $("#verifyBtn").disabled = !gameOnPc;
  $("#restoreBtn").disabled = !gameOnPc;
  $("#removeBtn").disabled = !gameOnPc;

  $("#aboutTitle").textContent = g.hasTranslation ? "SOBRE A TRADUÇÃO" : "SOBRE OS MODS";
  renderAbout(g);
  $("#techRows").innerHTML = [
    ["Plataforma", "Steam"],
    ["Local", g.gamePath || "Não instalado"],
    ["Versão da tradução", g.hasTranslation ? "v" + g.version : "—"],
    ["Mods", g.mods.length ? g.mods.length + " disponíveis" : "—"],
    ["Tamanho da tradução", fmtSize(g.sizeBytes)],
    ["Backup automático", state.config && state.config.automaticBackup === false ? "Desligado" : "Ativado"],
    ["Status", stateLabel(g)]
  ].map(([k, v]) => `<div class="tech-row"><span>${k}</span><b class="${v === "Ativado" ? "green" : ""}">${esc(v)}</b></div>`).join("");
}
function renderAbout(g) {
  document.querySelectorAll(".about-tabs button").forEach(b => b.classList.toggle("active", b.dataset.about === aboutTab));
  const body = $("#aboutBody");
  if (aboutTab === "notas") {
    body.innerHTML = g.changelog && g.changelog.length
      ? `<b>O que mudou na v${esc(g.version)}</b><ul>${g.changelog.map(c => `<li>${esc(c)}</li>`).join("")}</ul>`
      : "Sem notas de versão para este jogo ainda.";
  } else if (aboutTab === "creditos") {
    body.innerHTML = `Feito por <b>Gabriel Michel</b> (@GabrielMichell).<br>Traduções e mods gratuitos, com backup automático e restauração segura dos arquivos originais.`;
  } else {
    body.innerHTML = `${esc(g.description)}${g.changelog && g.changelog.length
      ? `<br><br><b>O que mudou na v${esc(g.version)}</b><ul>${g.changelog.map(c => `<li>${esc(c)}</li>`).join("")}</ul>` : ""}`;
  }
}
function modRow(g, m, withCheck) {
  const sel = modSelection(g);
  const statusBadge = m.status === "current" ? '<span class="badge badge-avail">Instalado</span>'
    : m.status === "different" ? '<span class="badge badge-mods">Atualização disponível</span>'
    : '<span class="badge badge-state">Não instalado</span>';
  return `<div class="mod-row">
    ${withCheck ? `<label class="check-row"><input type="checkbox" data-mod="${esc(m.id)}" ${sel.has(m.id) ? "checked" : ""} ${m.available === false ? "disabled" : ""}></label>` : ""}
    <img class="mod-ico" src="${esc(m.icon || "assets/tab-mods.png")}" alt="">
    <div class="mod-info"><h4>${esc(m.name)} <span class="game-ver">v${esc(m.version)}</span> ${statusBadge}</h4>
      <p>${esc(m.description)}</p>
      ${m.id === "vampire-conforto" ? `<p class="mod-warning"><b>Atenção:</b> na primeira vez, o jogo pode demorar para abrir. O mod ainda está em desenvolvimento e pode ter bugs e queda de desempenho.</p>` : ""}
      ${m.available === false && m.status !== "current" ? "<p><b>Indisponível por enquanto:</b> o pacote deste mod ainda não foi publicado no GitHub. Quando sair no catálogo, ele fica instalável aqui sozinho.</p>" : ""}
      ${m.changelog && m.changelog.length ? `<ul>${m.changelog.map(c => `<li>${esc(c)}</li>`).join("")}</ul>` : ""}
    </div>
    <div class="mod-actions">
      ${m.available !== false && m.status !== "current" ? `<button class="btn primary" data-install-mod="${esc(m.id)}">${m.status === "different" ? "Atualizar" : "Instalar"}</button>` : ""}
      ${m.status !== "none" && m.status !== "notinstalled" ? `<button class="btn danger" data-remove-mod="${esc(m.id)}">Desinstalar</button>` : ""}
    </div></div>`;
}
function wireModRows(g, root) {
  root.querySelectorAll("[data-mod]").forEach(cb => cb.onchange = () => {
    const sel = modSelection(g);
    cb.checked ? sel.add(cb.dataset.mod) : sel.delete(cb.dataset.mod);
  });
  root.querySelectorAll("[data-install-mod]").forEach(b => b.onclick = async () => {
    const m = g.mods.find(x => x.id === b.dataset.installMod);
    if (await confirmModal(`Instalar ${m.name}?`, "O Hub faz backup antes de instalar. Feche o jogo antes de continuar.", "Instalar"))
      send("installMod", {gameId: g.id, modId: m.id});
  });
  root.querySelectorAll("[data-remove-mod]").forEach(b => b.onclick = async () => {
    const m = g.mods.find(x => x.id === b.dataset.removeMod);
    if (await confirmModal(`Desinstalar ${m.name}?`, "Só esse mod sai; os outros continuam como estão.", "Desinstalar"))
      send("uninstallMod", {gameId: g.id, modId: m.id});
  });
}
function renderTabPanel(g) {
  const panel = $("#tabPanel");
  if (tab === "mods") {
    panel.innerHTML = g.mods.length
      ? `<div class="screen-head"><div><h2>Mods de ${esc(g.game)}</h2><p>Marque os mods que você quer. Cada um instala e desinstala separado, sem quebrar os outros.</p></div></div>`
        + g.mods.map(m => modRow(g, m, true)).join("")
        + `<div class="actions-bar"><span class="spacer"></span><button class="btn" id="modsBack">Voltar</button>
           <button class="btn primary" id="modsInstall">Instalar selecionados</button></div>`
      : `<div class="empty-note"><img src="assets/tab-mods.png" style="width:64px;height:64px;object-fit:contain"><br><b>Nenhum mod ativo ainda para ${esc(g.game)}.</b><br>Quando sair um mod, ele aparece aqui para instalar junto com a tradução.</div>`;
    wireModRows(g, panel);
    const back = $("#modsBack"); if (back) back.onclick = () => { tab = "traducao"; renderDetail(); };
    const inst = $("#modsInstall"); if (inst) inst.onclick = async () => {
      const ids = [...modSelection(g)];
      if (!ids.length) { toast("Marque pelo menos um mod."); return; }
      if (await confirmModal("Instalar mods selecionados?", "O Hub faz backup antes de instalar cada mod. Feche o jogo antes de continuar.", "Instalar"))
        send("installMods", {gameId: g.id, modIds: ids});
    };
  } else if (tab === "comunidade") {
    panel.innerHTML = `<div class="screen-head"><div><h2>Comunidade</h2><p>Créditos, GitHub e ajuda para reportar problema.</p></div></div>
      <div class="help-grid">
        <div class="help-card"><h3>Feito por Gabriel Michel</h3><p>Traduções e mods gratuitos para a comunidade brasileira. Veja todos os projetos no GitHub.</p>
          <p style="margin-top:14px"><button class="btn primary" id="commGithub">Abrir o GitHub</button></p></div>
        <div class="help-card"><h3>Reportar problema</h3><p>Achou um texto sem traduzir, um erro ou o jogo se comportou estranho? Conta pra gente na página do projeto.</p>
          <p style="margin-top:14px"><button class="btn" id="commReport">Reportar problema</button></p></div>
      </div>`;
    $("#commGithub").onclick = () => send("openUrl", {url: "https://github.com/GabrielMichell"});
    $("#commReport").onclick = () => send("reportProblem", {gameId: g.id});
  } else if (tab === "arquivos") {
    panel.innerHTML = `<div class="screen-head"><div><h2>Arquivos de ${esc(g.game)}</h2><p>Pasta do jogo, backup e restauração.</p></div></div>
      <div class="help-grid">
        <div class="help-card"><h3>Pasta do jogo</h3><p>${g.gamePath ? esc(g.gamePath) : "Jogo ainda não localizado neste PC."}</p>
          <p style="margin-top:14px;display:flex;gap:10px;flex-wrap:wrap">
            <button class="btn" id="fileOpen" ${g.gamePath ? "" : "disabled"}>Abrir pasta do jogo</button>
            <button class="btn" id="fileLocate">Localizar manualmente</button></p></div>
        <div class="help-card"><h3>Backup e restauração</h3><p>Antes de instalar, o Hub guarda os arquivos originais. Restaurar volta o jogo exatamente como estava, e a Steam pode verificar os arquivos se algo faltar.</p>
          <p style="margin-top:14px;display:flex;gap:10px;flex-wrap:wrap">
            <button class="btn" id="fileBackup">Ver os backups guardados</button>
            <button class="btn" id="fileSteam">Verificar pela Steam</button></p></div>
      </div>`;
    const fo = $("#fileOpen"); if (fo) fo.onclick = () => send("openFolder", {path: g.gamePath});
    $("#fileLocate").onclick = () => send("locate", {gameId: g.id});
    $("#fileBackup").onclick = () => send("openBackups", {});
    $("#fileSteam").onclick = () => send("steamValidate", {gameId: g.id});
  }
}
// ---------- telas do menu do topo ----------
function showView(v) {
  // Escanear Jogos é ação (escaneia a Steam), não tela: não fica ativo.
  if (v === "escanear") { send("scan", {}); toast("Escaneando os jogos instalados na Steam..."); v = "biblioteca"; }
  view = v;
  document.querySelectorAll("#topMenu button").forEach(b => b.classList.toggle("active", b.dataset.view === v));
  const screen = $("#screenView"), main = $("#mainView");
  if (v === "biblioteca") {
    screen.classList.add("hidden"); main.classList.remove("hidden");
    return;
  }
  main.classList.add("hidden"); screen.classList.remove("hidden");
  if (v === "config") renderConfig(screen);
  else if (v === "ajuda") renderHelp(screen);
}
function screenHead(title, sub) {
  return `<div class="screen-head"><button class="back-btn" onclick="showView('biblioteca')">← Voltar</button><div><h2>${title}</h2><p>${sub}</p></div></div>`;
}
function toggleRow(key, title, desc) {
  const on = !state.config || state.config[key] !== false;
  return `<div class="toggle-row"><div><b>${title}</b><small>${desc}</small></div>
    <label class="switch"><input type="checkbox" data-config="${key}" ${on ? "checked" : ""}><i></i></label></div>`;
}
function renderConfig(screen) {
  screen.innerHTML = screenHead("Configurações", "Tudo aqui tem efeito de verdade e fica salvo neste PC.")
    + `<div class="config-grid">
      <div class="config-card"><h3>GERAL</h3>
        ${toggleRow("scanSteamOnStartup","Escanear a Steam ao iniciar","Procura os jogos instalados assim que o Hub abre.")}
        ${toggleRow("confirmBeforeInstallOrRemove","Confirmar antes de instalar ou remover","Mostra uma confirmação antes de mexer nos arquivos do jogo.")}
        ${toggleRow("showTechnicalLogOnError","Mostrar log técnico quando houver erro","Ajuda a entender o que aconteceu se algo falhar.")}
      </div>
      <div class="config-card"><h3>DOWNLOADS E ATUALIZAÇÕES</h3>
        ${toggleRow("checkCatalogOnStartup","Verificar catálogo ao iniciar","Busca traduções e versões novas ao abrir.")}
        ${toggleRow("checkAppUpdateOnStartup","Verificar atualização do app ao iniciar","O Hub se atualiza sozinho quando sai versão nova.")}
        ${toggleRow("notifyTranslationUpdates","Avisar atualização de tradução","Mostra quando uma tradução instalada tem versão nova.")}
      </div>
      <div class="config-card"><h3>BACKUP E SEGURANÇA</h3>
        ${toggleRow("automaticBackup","Backup automático","Guarda os arquivos originais antes de instalar. Desligar é arriscado: sem backup, restaurar depende da Steam.")}
        <div class="toggle-row"><div><b>Backups guardados</b><small>Veja as cópias de segurança que o Hub fez.</small></div>
          <button class="btn" id="cfgBackups">Abrir pasta</button></div>
      </div>
      <div class="config-card"><h3>APARÊNCIA E AVANÇADO</h3>
        <div class="toggle-row"><div><b>Cache de capas</b><small>Limpa as capas baixadas; elas baixam de novo sozinhas.</small></div>
          <button class="btn" id="cfgCache">Limpar cache</button></div>
        <div class="toggle-row"><div><b>Pasta do Hub</b><small>Configurações, backups e registros ficam aqui.</small></div>
          <button class="btn" id="cfgFolder">Abrir pasta</button></div>
        <div class="toggle-row"><div><b>Registro (log)</b><small>O que o Hub fez nesta sessão.</small></div>
          <button class="btn" id="cfgLog">Ver log</button></div>
      </div>
    </div>`;
  screen.querySelectorAll("[data-config]").forEach(cb => cb.onchange = () => {
    if (!state.config) state.config = {};
    state.config[cb.dataset.config] = cb.checked;
    send("setConfig", {key: cb.dataset.config, value: cb.checked});
    toast("Configuração salva.");
  });
  $("#cfgBackups").onclick = () => send("openBackups", {});
  $("#cfgCache").onclick = () => send("clearCoverCache", {});
  $("#cfgFolder").onclick = () => send("openHubFolder", {});
  $("#cfgLog").onclick = () => send("showLog", {});
}
function renderHelp(screen) {
  const steps = [
    ["1. Escolher o jogo", "Na biblioteca à esquerda, clique no jogo. Use a busca e os filtros (Todos, Instalados, Atualizáveis) para achar rápido."],
    ["2. Marcar tradução e mods", "Na aba Tradução você vê o pacote PT-BR. Na aba Mods, marque os mods que quiser — dá para instalar só a tradução, só os mods ou os dois juntos."],
    ["3. Instalar", "Clique no botão verde grande. Antes de mexer em qualquer arquivo, o Hub faz backup automático dos originais e confere o download (SHA-256)."],
    ["4. Atualizar", "Quando sair versão nova, o jogo aparece como Atualizável e o botão verde vira Atualizar. Suas configurações e saves ficam intactos."],
    ["5. Verificar Arquivos", "Confere se os arquivos instalados estão certinhos, comparando com o registro da instalação. Use se o jogo se comportar estranho depois de uma atualização dele."],
    ["6. Restaurar e desinstalar", "Restaurar Original volta o jogo exatamente como estava usando o backup. Desinstalar remove a tradução e todos os mods instalados pelo Hub neste jogo. Na tela de mods, cada mod também pode sair separado."],
    ["7. Jogo não encontrado?", "Clique em Localizar jogo manualmente e aponte a pasta onde o jogo está instalado. O Hub lembra dela nas próximas vezes."],
    ["8. Backup sempre", "Toda instalação guarda os arquivos originais antes. Se algo der errado, dá para voltar atrás com segurança — e a Steam ainda pode verificar os arquivos do jogo."]
  ];
  screen.innerHTML = screenHead("Ajuda", "Como usar o BR Patch Hub, passo a passo e sem complicação.")
    + `<div class="help-grid">${steps.map(([t, p]) => `<div class="help-card"><h3>${t}</h3><p>${p}</p></div>`).join("")}</div>
       <div class="help-card" style="margin-top:16px"><h3>Feito por Gabriel Michel</h3>
       <p>Traduções e mods gratuitos para a comunidade brasileira.</p>
       <p style="margin-top:14px"><button class="btn primary" id="helpGithub">Abrir o GitHub do Gabriel Michel ↗</button></p></div>`;
  $("#helpGithub").onclick = () => send("openUrl", {url: "https://github.com/GabrielMichell"});
}
// ---------- ações principais ----------
$("#installBtn").onclick = async () => {
  const g = game();
  if (!g.hasTranslation) {
    const ids = [...modSelection(g)];
    if (!ids.length) { tab = "mods"; renderDetail(); return; }
    if (await confirmModal("Instalar mods selecionados?", "O Hub faz backup antes de instalar cada mod. Feche o jogo antes de continuar.", "Instalar"))
      send("installMods", {gameId: g.id, modIds: ids});
    return;
  }
  if (g.state === "notfound") { warnGameNotFound(g); return; }
  const modIds = [...modSelection(g)];
  const wantTranslation = translationSelection(g) || !modIds.length;
  if (!wantTranslation && !modIds.length) { toast("Marque a tradução ou pelo menos um mod."); return; }
  const what = wantTranslation && modIds.length ? "a tradução e o mod"
    : modIds.length ? (modIds.length === 1 ? "só o mod" : `só os ${modIds.length} mods`)
    : "só a tradução";
  if (await confirmModal(`Instalar ${what}?`,
      "O Hub faz backup antes de mexer em qualquer arquivo e confere o download (SHA-256). Feche o jogo antes de continuar.", "Instalar"))
    send("installSelection", {gameId: g.id, translation: wantTranslation, modIds});
};
$("#verifyBtn").onclick = () => send("verify", {gameId: game().id});
$("#restoreBtn").onclick = async () => {
  const g = game();
  if (await confirmModal("Restaurar o jogo original?", "A tradução e os mods instalados pelo Hub saem e os arquivos originais voltam do backup.", "Restaurar"))
    send("restore", {gameId: g.id});
};
$("#removeBtn").onclick = async () => {
  const g = game();
  if (await confirmModal("Desinstalar?", g.hasTranslation
      ? "A tradução e todos os mods instalados pelo Hub neste jogo saem, e os arquivos originais voltam do backup."
      : "Todos os mods instalados pelo Hub neste jogo serão removidos.", "Desinstalar"))
    send("uninstall", {gameId: g.id});
};
$("#locateBtn").onclick = () => warnGameNotFound(game());
$("#githubLink").onclick = () => send("openUrl", {url: game().releaseUrl || "https://github.com/GabrielMichell"});
$("#reportLink").onclick = () => send("reportProblem", {gameId: game().id});
$("#profile").onclick = () => send("openUrl", {url: "https://github.com/GabrielMichell"});
$("#logLink").onclick = () => send("showLog", {});
document.querySelectorAll("#topMenu button").forEach(b => b.onclick = () => showView(b.dataset.view));
document.querySelectorAll("#tabs button").forEach(b => b.onclick = () => { tab = b.dataset.tab; renderDetail(); });
document.querySelectorAll(".about-tabs button").forEach(b => b.onclick = () => { aboutTab = b.dataset.about; renderAbout(game()); });
document.querySelectorAll("#filters button").forEach(b => b.onclick = () => { filter = b.dataset.filter; renderFilters(); renderList(); });
const onSearch = v => { search = v.trim().toLowerCase(); renderList(); };
$("#topSearch").oninput = e => { $("#sideSearch").value = e.target.value; onSearch(e.target.value); };
$("#sideSearch").oninput = e => { $("#topSearch").value = e.target.value; onSearch(e.target.value); };

function renderAll() {
  $("#appVersion").textContent = "v" + (state.appVersion || "3.3.2");
  $("#footRight").innerHTML = `v${esc(state.appVersion || "3.3.2")} &nbsp;•&nbsp; ${state.connected ? "Conectado ao GitHub" : "Sem conexão — usando catálogo guardado"} &nbsp;•&nbsp; <button id="logLink2">Ver log</button>`;
  $("#logLink2").onclick = () => send("showLog", {});
  renderFilters(); renderList(); renderDetail();
  if (view !== "biblioteca") showView(view);
}
let progressDoneAt = 0, progressCloseTimer = null;
function hideProgress() {
  progressDoneAt = Date.now();
  clearTimeout(progressCloseTimer);
  $("#progressOverlay").classList.add("hidden");
}
$("#progressClose").onclick = hideProgress;
if (bridge) {
  bridge.addEventListener("message", e => {
    const m = e.data || {};
    if (m.type === "state") {
      state = m.state;
      if (!state.games.some(g => g.id === selectedId)) selectedId = (state.games[0] || {}).id;
      renderAll();
    } else if (m.type === "progress") {
      const pct = m.percent == null ? null : Math.max(0, Math.min(100, m.percent));
      // Aviso de 100% atrasado, chegando depois do fim, não reabre a tela.
      if (pct >= 100 && $("#progressOverlay").classList.contains("hidden") && Date.now() < progressDoneAt + 3000) return;
      $("#progressOverlay").classList.remove("hidden");
      $("#progressTitle").textContent = m.title || "Trabalhando...";
      $("#progressMsg").textContent = m.message || "";
      $("#progressFill").style.width = (pct == null ? 35 : pct) + "%";
      $("#progressPct").textContent = pct == null ? "" : pct + "%";
      clearTimeout(progressCloseTimer);
      // Chegou em 100%: fecha sozinha mesmo se o aviso de fim se perder.
      if (pct >= 100) progressCloseTimer = setTimeout(hideProgress, 900);
    } else if (m.type === "done") {
      hideProgress();
      if (m.message) toast(m.message);
    } else if (m.type === "toast") toast(m.message);
  });
  send("ready", {});
}
renderAll();
