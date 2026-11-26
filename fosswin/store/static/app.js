/* fosswin store front-end */
"use strict";

const state = {
  packages: [],
  categories: [],
  view: "home",
  detail: null,
  filter: null,
  pollTimers: {},
};

const $ = (sel) => document.querySelector(sel);
const main = $("#main");

async function api(path, opts) {
  const resp = await fetch(path, opts);
  const data = await resp.json().catch(() => ({}));
  if (!resp.ok) throw new Error(data.error || `HTTP ${resp.status}`);
  return data;
}

function toast(msg, isErr) {
  const t = $("#toast");
  t.textContent = msg;
  t.className = "toast" + (isErr ? " err" : "");
  t.hidden = false;
  clearTimeout(toast._t);
  toast._t = setTimeout(() => (t.hidden = true), 3500);
}

function tileHTML(p, size) {
  const letter = `<span>${(p.name[0] || "f").toUpperCase()}</span>`;
  if (p.icon) {
    return `<div class="tile" style="background:${brandColor(p.id)}">${letter}<img src="${p.icon}" alt="" loading="lazy" onerror="this.remove()"></div>`;
  }
  return `<div class="tile" style="background:${brandColor(p.id)}">${letter}</div>`;
}

const BRANDS = ["#0078D4", "#107C10", "#C42B1C", "#5C2D91", "#CA5010", "#038387", "#986F0B", "#E3008C"];
function brandColor(id) {
  let h = 0;
  for (const c of id) h = (h * 31 + c.charCodeAt(0)) >>> 0;
  return BRANDS[h % BRANDS.length];
}

function cardHTML(p) {
  const badge = p.installed
    ? `<span class="free">✓ Installed</span>`
    : `<span class="free">Free</span>`;
  const replaces = p.replaces.length
    ? `<div class="replaces">Replaces: ${escapeHTML(p.replaces.slice(0, 2).join(", "))}${p.replaces.length > 2 ? "…" : ""}</div>`
    : "";
  return `<div class="card" data-id="${p.id}" tabindex="0">
    <div class="card-top">${tileHTML(p)}${`<div><h3>${escapeHTML(p.name)}</h3><div class="sub">${escapeHTML(p.category)} · ${escapeHTML(p.license)}</div></div>`}</div>
    <div class="summary">${escapeHTML(p.summary)}</div>
    ${replaces}
    <div class="card-foot">${badge}<button class="btn ${p.installed ? "ok-btn" : "accent"}">${p.installed ? "Open" : "Get"}</button></div>
  </div>`;
}

function escapeHTML(s) {
  return String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
}

function show(view) {
  state.view = view;
  for (const v of ["home-view", "grid-view", "detail-view"]) $("#" + v).hidden = true;
  if (view === "home") $("#home-view").hidden = false;
  if (view === "grid") $("#grid-view").hidden = false;
  if (view === "detail") $("#detail-view").hidden = false;
  document.querySelectorAll(".nav-item").forEach((b) => b.classList.toggle("active", b.dataset.nav === view || (view === "grid" && b.dataset.nav === "all")));
  main.scrollTop = 0;
}

async function loadPackages(q) {
  const data = await api("/api/packages" + (q ? "?q=" + encodeURIComponent(q) : ""));
  state.packages = data.packages;
  state.categories = data.categories;
  renderCats();
  return data.packages;
}

function renderCats() {
  const box = $("#cats");
  box.innerHTML = "";
  for (const c of state.categories) {
    const b = document.createElement("button");
    b.className = "nav-item";
    b.innerHTML = `<span class="ic" style="font-size:12px">▸</span><span>${escapeHTML(c)}</span>`;
    b.onclick = () => showGrid(state.packages.filter((p) => p.category === c), c);
    box.appendChild(b);
  }
}

function renderGrid(pkgs, title) {
  $("#grid-title").textContent = title;
  $("#grid").innerHTML = pkgs.length
    ? pkgs.map(cardHTML).join("")
    : `<div class="empty">No packages found.</div>`;
  document.querySelectorAll("#grid .card").forEach((card) => {
    card.onclick = () => openDetail(card.dataset.id);
    card.onkeydown = (e) => e.key === "Enter" && openDetail(card.dataset.id);
  });
  show("grid");
}

function renderHome() {
  const featured = state.packages.slice(0, 3);
  const hero = featured.length ? featured[Math.floor(Math.random() * featured.length)] : null;
  const heroHTML = hero ? `
    <div class="hero">
      <div class="hero-body">
        <div class="kicker">Featured free alternative</div>
        <h2>${escapeHTML(hero.name)}</h2>
        <p>${escapeHTML(hero.summary)}</p>
        <button class="btn accent" data-hero="${hero.id}">${hero.installed ? "Open" : "Get"}</button>
      </div>
      ${hero.og ? `<img src="${hero.og}" alt="" onerror="this.remove()">` : ""}
    </div>` : "";
  const cats = state.categories.map((c) => {
    const items = state.packages.filter((p) => p.category === c);
    return `<div class="section-title">${escapeHTML(c)}</div>
      <div class="grid">${items.map(cardHTML).join("")}</div>`;
  }).join("");
  $("#home-view").innerHTML = heroHTML +
    `<div class="section-title">Top free alternatives to paid software</div>
     <div class="grid">${state.packages.map(cardHTML).join("")}</div>` + cats;
  document.querySelectorAll("#home-view .card").forEach((card) => {
    card.onclick = () => openDetail(card.dataset.id);
  });
  const hb = document.querySelector("[data-hero]");
  if (hb) hb.onclick = () => openDetail(hb.dataset.hero);
  show("home");
}

async function openDetail(id) {
  const p = await api("/api/package/" + encodeURIComponent(id));
  state.detail = p;
  const shots = [p.og, p.icon ? p.og + "&v=2" : null, p.og ? p.og + "&repo=1" : null].filter(Boolean);
  const installed = p.installed;
  $("#detail-view").innerHTML = `
    <button class="back">‹ Back</button>
    <div class="detail-head">
      ${tileHTML(p)}
      <div>
        <h1>${escapeHTML(p.name)}</h1>
        <div class="detail-meta">
          <span>${escapeHTML(p.repo || "direct download")}</span>
          <span>${escapeHTML(p.license)}</span>
          <span>${escapeHTML(p.category)}</span>
          <span>${p.tag ? "version " + escapeHTML(p.tag) : "latest release"}</span>
        </div>
      </div>
    </div>
    <div class="detail-actions">
      ${installed
        ? `<button class="btn ok-btn" disabled>✓ Installed${p.installed_tag ? " (" + escapeHTML(p.installed_tag) + ")" : ""}</button>
           <button class="btn danger-btn" id="uninstallBtn">Uninstall</button>`
        : `<button class="btn accent" id="installBtn">Get — free</button>`}
      <span class="free">Free · open source</span>
    </div>
    <div class="progress" id="prog"><div></div></div>
    <div class="joblog" id="joblog"></div>
    <div class="detail-cols">
      <div>
        <div class="panel">
          <h2>About</h2>
          <p>${escapeHTML(p.summary)}</p>
          ${p.notes ? `<p>${escapeHTML(p.notes)}</p>` : ""}
        </div>
        <div class="panel">
          <h2>Replaces paid software</h2>
          ${p.replaces.map((r) => `<span class="chip">${escapeHTML(r)}</span>`).join("") || "—"}
        </div>
        <div class="panel">
          <h2>Screenshots</h2>
          <div class="shots">${shots.map((s) => `<img src="${s}" loading="lazy" alt="${escapeHTML(p.name)}" onerror="this.parentElement.remove()">`).join("")}</div>
        </div>
      </div>
      <div>
        <div class="panel">
          <h2>Details</h2>
          <dl class="kv">
            <dt>Publisher</dt><dd>${p.repo ? `<a href="https://github.com/${escapeHTML(p.repo)}" target="_blank" rel="noopener">${escapeHTML(p.repo)}</a>` : "—"}</dd>
            <dt>Homepage</dt><dd><a href="${escapeHTML(p.homepage)}" target="_blank" rel="noopener">${escapeHTML(p.homepage)}</a></dd>
            <dt>License</dt><dd>${escapeHTML(p.license)}</dd>
            <dt>Install type</dt><dd>${escapeHTML(p.install_type)}</dd>
            <dt>Verification</dt><dd>${p.checksum === "none" ? `<span class="chip warn">no published checksum — use --allow-unverified</span>` : `<span class="chip">SHA-256 ${escapeHTML(p.checksum)}</span>`}</dd>
          </dl>
        </div>
      </div>
    </div>`;
  $("#detail-view .back").onclick = () => (state.view === "home" ? renderHome() : renderGrid(state.packages, "All apps"));
  const ib = $("#installBtn");
  if (ib) ib.onclick = () => startJob("install", p.id);
  const ub = $("#uninstallBtn");
  if (ub) ub.onclick = () => startJob("uninstall", p.id);
  show("detail");
}

async function startJob(kind, id) {
  const btn = $("#installBtn") || $("#uninstallBtn");
  if (btn) btn.disabled = true;
  $("#prog").classList.add("on");
  const log = $("#joblog");
  log.classList.add("on");
  log.textContent = "";
  try {
    const { job } = await api("/api/" + kind, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ id }),
    });
    await pollJob(job, id);
  } catch (e) {
    toast(e.message, true);
    $("#prog").classList.remove("on");
    if (btn) btn.disabled = false;
  }
}

async function pollJob(jobId, pid) {
  const log = $("#joblog");
  for (;;) {
    await new Promise((r) => setTimeout(r, 500));
    const j = await api("/api/jobs/" + jobId);
    if (j.log && j.log.length) log.textContent = j.log.join("\n");
    log.scrollTop = log.scrollHeight;
    if (j.status === "done") {
      $("#prog").classList.remove("on");
      await loadPackages();
      if (j.ok) {
        toast(j.kind === "install" ? `${pid} installed ✓ (SHA-256 verified)` : `${pid} uninstalled`);
        await openDetail(pid);
      } else {
        toast((j.log.find((l) => l.startsWith("error:")) || "failed"), true);
        const btn = $("#installBtn") || $("#uninstallBtn");
        if (btn) btn.disabled = false;
      }
      return;
    }
  }
}

function renderInstalled(installed) {
  const ids = Object.keys(installed.packages || {});
  if (!ids.length) {
    $("#grid").innerHTML = `<div class="empty">Nothing installed yet — browse the store and hit “Get”. Installs are SHA-256 verified before anything runs.</div>`;
  } else {
    const mine = state.packages.filter((p) => p.installed);
    $("#grid").innerHTML = mine.length ? mine.map(cardHTML).join("") : ids.map((i) => `<div class="card"><h3>${escapeHTML(i)}</h3></div>`).join("");
    document.querySelectorAll("#grid .card[data-id]").forEach((c) => (c.onclick = () => openDetail(c.dataset.id)));
  }
  $("#grid-title").textContent = "Installed";
  show("grid");
}

async function boot() {
  const theme = localStorage.getItem("fosswin-theme");
  if (theme) document.documentElement.dataset.theme = theme;
  $("#themeToggle").onclick = () => {
    const cur = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
    document.documentElement.dataset.theme = cur;
    localStorage.setItem("fosswin-theme", cur);
  };
  document.querySelectorAll(".nav-item[data-nav]").forEach((b) => {
    b.onclick = async () => {
      if (b.dataset.nav === "home") { renderHome(); }
      if (b.dataset.nav === "all") { await loadPackages(); renderGrid(state.packages, "All apps"); }
      if (b.dataset.nav === "installed") { await loadPackages(); renderInstalled(await api("/api/installed")); }
    };
  });
  let deb;
  $("#search").oninput = (e) => {
    clearTimeout(deb);
    deb = setTimeout(async () => {
      const q = e.target.value.trim();
      if (!q) { renderHome(); return; }
      const pkgs = await loadPackages(q);
      renderGrid(pkgs, `Results for “${q}”`);
    }, 250);
  };
  try {
    await loadPackages();
    renderHome();
  } catch (e) {
    $("#home-view").innerHTML = `<div class="empty">Could not load the catalog: ${escapeHTML(e.message)}</div>`;
  }
}

boot();
