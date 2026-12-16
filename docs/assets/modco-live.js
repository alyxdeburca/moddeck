// Live data hydration for modco.ie and modco.ie/deck.
// Pages render complete static values first; this enhances counts, release links, and library tabs.

const STATS_URL = "https://db.modco.ie/stats/stats.json";
const RELEASES_API = "https://api.github.com/repos/alyxdeburca/moddeck/releases?per_page=5";

function fmtInt(n) {
  return Number.isFinite(n) ? n.toLocaleString("en-US") : "";
}

function fmtSize(bytes) {
  if (!Number.isFinite(bytes) || bytes <= 0) return "";
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

async function hydrateStats() {
  const modsEls = document.querySelectorAll("[data-live-mods]");
  const dlEls = document.querySelectorAll("[data-live-downloads]");
  if (!modsEls.length && !dlEls.length) return;
  try {
    const resp = await fetch(STATS_URL, { mode: "cors" });
    if (!resp.ok) return;
    const data = await resp.json();
    if (typeof data.totalMods === "number") {
      const formatted = fmtInt(data.totalMods);
      modsEls.forEach((el) => { el.textContent = formatted; });
    }
    if (typeof data.totalDownloads === "number") {
      const formatted = fmtInt(data.totalDownloads);
      dlEls.forEach((el) => { el.textContent = formatted; });
    }
  } catch {
    // Keep server-rendered fallback counts.
  }
}

async function hydrateReleases() {
  const versionEls = document.querySelectorAll("[data-release-version]");
  const linuxCard = document.querySelector("[data-dl-os='linux']");
  const macCard = document.querySelector("[data-dl-os='macos']");
  const winCard = document.querySelector("[data-dl-os='windows']");
  const sumsLink = document.querySelector("[data-dl-checksums]");
  const notesLink = document.querySelector("[data-dl-notes]");
  if (!versionEls.length && !linuxCard && !macCard && !winCard) return;

  try {
    const resp = await fetch(RELEASES_API, {
      headers: { Accept: "application/vnd.github+json" },
    });
    if (!resp.ok) return;
    const list = await resp.json();
    if (!Array.isArray(list) || !list.length) return;
    const rel = list.find((r) => !r.draft && Array.isArray(r.assets) && r.assets.length > 0) || list[0];
    if (!rel) return;

    if (rel.tag_name) {
      versionEls.forEach((el) => { el.textContent = rel.tag_name; });
      document.querySelectorAll("[data-release-kicker]").forEach((el) => {
        el.innerHTML = `<span class="dot" aria-hidden="true"></span>ModDeck ${rel.tag_name} now available`;
      });
    }
    if (notesLink && rel.html_url) {
      notesLink.href = rel.html_url;
    }
    const assets = Array.isArray(rel.assets) ? rel.assets : [];
    const bindAsset = (card, predicate) => {
      if (!card) return;
      const asset = assets.find(predicate);
      if (!asset) return;
      card.href = asset.browser_download_url;
      const fileEl = card.querySelector("[data-dl-file]");
      const sizeEl = card.querySelector("[data-dl-size]");
      if (fileEl) fileEl.textContent = asset.name;
      if (sizeEl) sizeEl.textContent = fmtSize(asset.size);
    };
    bindAsset(linuxCard, (a) => /\.appimage$/i.test(a.name));
    bindAsset(macCard, (a) => /\.dmg$/i.test(a.name));
    bindAsset(winCard, (a) => /-setup\.exe$/i.test(a.name) || /\.exe$/i.test(a.name));
    const sums = assets.find((a) => /^SHA256SUMS\.txt$/i.test(a.name));
    if (sumsLink && sums) {
      sumsLink.href = sums.browser_download_url;
    }
  } catch {
    // Keep static v1.0.0-beta.3 release URLs.
  }
}

function initScreenTabs() {
  const tabs = document.querySelectorAll("[data-deck-tab]");
  const img = document.getElementById("deck-screen-img");
  if (!tabs.length || !img) return;

  tabs.forEach((btn) => {
    btn.addEventListener("click", () => {
      const src = btn.getAttribute("data-screen-src");
      const alt = btn.getAttribute("data-screen-alt");
      if (!src) return;
      tabs.forEach((other) => {
        const active = other === btn;
        other.setAttribute("aria-selected", active ? "true" : "false");
        other.classList.toggle("is-active", active);
      });
      img.src = src;
      if (alt) img.alt = alt;
    });
  });
}

function initModCoHub() {
  const hub = document.getElementById("modco-hub-dg");
  const imgA = document.getElementById("modco-preview-img");
  const imgB = document.getElementById("modco-preview-img-next");
  const preview = document.getElementById("modco-repo-preview");
  const repoA = document.getElementById("modco-repo-slide-a");
  const repoB = document.getElementById("modco-repo-slide-b");
  if (!hub || !imgA || !imgB || !preview || !repoA || !repoB) return;

  function fillRepoSlide(slide, info) {
    const title = slide.querySelector("[data-rp-title]");
    const tag = slide.querySelector("[data-rp-tag]");
    const desc = slide.querySelector("[data-rp-desc]");
    const chips = slide.querySelector("[data-rp-chips]");
    const url = slide.querySelector("[data-rp-url]");
    if (title) title.textContent = info.title;
    if (tag) tag.textContent = info.tag;
    if (desc) desc.textContent = info.desc;
    if (url) url.textContent = info.displayUrl;
    if (chips) {
      chips.innerHTML = info.chips
        .map((c) => `<span class="repo-preview__chip">${c}</span>`)
        .join("");
    }
  }

  const CONSOLE_SHOTS = {
    ps3: [
      {
        src: "assets/screens/game-mods.png",
        srcset: "assets/screens/sm/game-mods.png 720w, assets/screens/game-mods.png 1566w",
        alt: "ModDeck PlayStation 3 Game Mods library",
      },
      {
        src: "assets/screens/pkg-store.png",
        srcset: "assets/screens/sm/pkg-store.png 720w, assets/screens/pkg-store.png 1566w",
        alt: "ModDeck PlayStation 3 PKG Store catalogue",
      },
      {
        src: "assets/screens/game-cheats.png",
        srcset: "assets/screens/sm/game-cheats.png 720w, assets/screens/game-cheats.png 1566w",
        alt: "ModDeck PlayStation 3 live PS3MAPI Game Cheats",
      },
    ],
    ps4: [
      {
        src: "assets/screens/homebrew.png",
        srcset: "assets/screens/sm/homebrew.png 720w, assets/screens/homebrew.png 1566w",
        alt: "ModDeck PlayStation 4 Homebrew & GoldHEN package browser",
      },
      {
        src: "assets/screens/pkg-store.png",
        srcset: "assets/screens/sm/pkg-store.png 720w, assets/screens/pkg-store.png 1566w",
        alt: "ModDeck PlayStation PKG Store catalogue",
      },
    ],
    "xbox 360": [
      {
        src: "assets/screens/trainers.png",
        srcset: "assets/screens/sm/trainers.png 720w, assets/screens/trainers.png 1566w",
        alt: "ModDeck Xbox 360 Aurora trainers indexed by Title ID",
      },
      {
        src: "assets/screens/xbox360-game-mods.png",
        srcset: "assets/screens/sm/xbox360-game-mods.png 720w, assets/screens/xbox360-game-mods.png 1558w",
        alt: "ModDeck Xbox 360 Game Mods library",
      },
      {
        src: "assets/screens/xbox360-tools.png",
        srcset: "assets/screens/sm/xbox360-tools.png 720w, assets/screens/xbox360-tools.png 1558w",
        alt: "ModDeck Xbox 360 XBDM, DashLaunch, and STFS tools",
      },
    ],
  };

  const REPO_LINKS = {
    moddeck: {
      url: "https://github.com/alyxdeburca/moddeck",
      displayUrl: "github.com/alyxdeburca/moddeck",
      title: "alyxdeburca/moddeck",
      tag: "Rust + GPUI",
      desc: "Cross-platform native console mod manager for PlayStation 3, PlayStation 4, and Xbox 360.",
      chips: ["v1.0.0-beta.3", "Linux .AppImage", "macOS .dmg", "Windows .exe"],
    },
    next: {
      url: "https://github.com/alyxdeburca/moddeck-next",
      displayUrl: "github.com/alyxdeburca/moddeck-next",
      title: "alyxdeburca/moddeck-next",
      tag: "ModDeck Next",
      desc: "Development repository mirror tracking the next generation of ModDeck and ModCo native console tools.",
      chips: ["Rust workspace", "feat/rust-port-phase0", "PS3 / PS4 / Xbox 360"],
    },
    "open source": {
      url: "https://github.com/alyxdeburca",
      displayUrl: "github.com/alyxdeburca",
      title: "@alyxdeburca",
      tag: "GitHub Profile",
      desc: "All public ModCo repositories, desktop releases, and open-source console tooling on GitHub.",
      chips: ["moddeck", "moddeck-next", "moddeck-db"],
    },
  };

  const idx = { ps3: 0, ps4: 0, "xbox 360": 0 };
  let activeConsole = "ps3";
  let frontImg = imgA;
  let backImg = imgB;
  let swapSeq = 0;
  let hoverTimer = null;
  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  function stopHoverCycle() {
    if (hoverTimer !== null) {
      clearInterval(hoverTimer);
      hoverTimer = null;
    }
  }

  function crossfadeTo(shot) {
    if (frontImg.getAttribute("src") === shot.src) return;
    const mySeq = ++swapSeq;
    const incoming = backImg;
    const outgoing = frontImg;

    const commit = () => {
      if (mySeq !== swapSeq) return;
      incoming.style.zIndex = "2";
      outgoing.style.zIndex = "1";
      incoming.alt = shot.alt;
      incoming.removeAttribute("aria-hidden");
      incoming.classList.remove("is-fading");
      outgoing.classList.add("is-fading");
      outgoing.setAttribute("aria-hidden", "true");
      frontImg = incoming;
      backImg = outgoing;
    };

    incoming.srcset = shot.srcset;
    incoming.src = shot.src;
    if (incoming.complete && incoming.naturalWidth > 0) {
      requestAnimationFrame(commit);
    } else {
      incoming.addEventListener("load", commit, { once: true });
    }
  }

  function selectHubNode(activeNode) {
    hub.querySelectorAll(".dg-node[data-modco-wired]").forEach((el) => {
      const on = el === activeNode;
      el.classList.toggle("is-selected", on);
      if (el.dataset.modcoWired === "console") {
        el.setAttribute("aria-pressed", on ? "true" : "false");
      }
    });
  }

  function showConsoleShot(key, node, advance) {
    hideRepoPreview();
    const list = CONSOLE_SHOTS[key];
    if (advance) {
      idx[key] = (idx[key] + 1) % list.length;
    }
    activeConsole = key;
    selectHubNode(node);
    crossfadeTo(list[idx[key]]);
  }

  const previewCard = preview.closest("a.card--link");
  const defaultCardHref = previewCard ? previewCard.getAttribute("href") : null;
  let frontRepo = repoA;
  let backRepo = repoB;
  let activeRepoTitle = null;
  let repoHideTimer = null;

  function clearRepoHideTimer() {
    if (repoHideTimer !== null) {
      clearTimeout(repoHideTimer);
      repoHideTimer = null;
    }
  }

  function setPreviewCardLink(url) {
    if (!previewCard) return;
    if (url) {
      previewCard.setAttribute("href", url);
      previewCard.setAttribute("target", "_blank");
      previewCard.setAttribute("rel", "noopener noreferrer");
    } else if (defaultCardHref) {
      previewCard.setAttribute("href", defaultCardHref);
      previewCard.removeAttribute("target");
      previewCard.removeAttribute("rel");
    }
  }

  function showRepoPreview(info, node) {
    clearRepoHideTimer();
    stopHoverCycle();
    if (node) selectHubNode(node);
    setPreviewCardLink(info.url);

    if (preview.hidden) {
      fillRepoSlide(frontRepo, info);
      frontRepo.style.zIndex = "2";
      backRepo.style.zIndex = "1";
      frontRepo.removeAttribute("aria-hidden");
      frontRepo.classList.remove("is-fading");
      backRepo.classList.add("is-fading");
      backRepo.setAttribute("aria-hidden", "true");
      activeRepoTitle = info.title;
      preview.hidden = false;
      return;
    }

    if (activeRepoTitle === info.title) return;

    const incoming = backRepo;
    const outgoing = frontRepo;
    fillRepoSlide(incoming, info);
    incoming.style.zIndex = "2";
    outgoing.style.zIndex = "1";
    incoming.removeAttribute("aria-hidden");
    incoming.classList.remove("is-fading");
    outgoing.classList.add("is-fading");
    outgoing.setAttribute("aria-hidden", "true");
    frontRepo = incoming;
    backRepo = outgoing;
    activeRepoTitle = info.title;
  }

  function hideRepoPreview() {
    clearRepoHideTimer();
    preview.hidden = true;
    activeRepoTitle = null;
    setPreviewCardLink(null);
  }

  function scheduleHideRepoPreview() {
    clearRepoHideTimer();
    repoHideTimer = setTimeout(() => {
      repoHideTimer = null;
      preview.hidden = true;
      activeRepoTitle = null;
      setPreviewCardLink(null);
    }, 180);
  }

  function wireNodes() {
    const nodes = hub.querySelectorAll(".dg-node:not(.dg-node--core):not(.dg-node--core-pill)");
    if (!nodes.length) return false;
    const isTouchOnly = window.matchMedia("(hover: none)").matches;

    nodes.forEach((node) => {
      if (node.dataset.modcoWired) return;
      const lblEl = node.querySelector(".dg-label, .dg-cap__l");
      const rawLabel = (lblEl ? lblEl.textContent : node.dataset.id || "").trim();
      const key = (rawLabel || node.dataset.id || "").trim().toLowerCase();

      if (CONSOLE_SHOTS[key]) {
        node.dataset.modcoWired = "console";
        node.setAttribute("role", "button");
        node.setAttribute("tabindex", "0");
        node.setAttribute("aria-label", `Preview and cycle ${rawLabel} screenshots in ModDeck`);
        node.setAttribute("aria-pressed", key === activeConsole ? "true" : "false");
        if (key === activeConsole) node.classList.add("is-selected");

        const scheduleCycle = () => {
          stopHoverCycle();
          if (!reducedMotion && CONSOLE_SHOTS[key].length > 1) {
            hoverTimer = setInterval(() => {
              showConsoleShot(key, node, true);
            }, 1800);
          }
        };

        const startCycle = () => {
          const same = activeConsole === key;
          showConsoleShot(key, node, same);
          scheduleCycle();
        };

        node.addEventListener("mouseenter", startCycle);
        node.addEventListener("mouseleave", stopHoverCycle);
        node.addEventListener("focus", () => showConsoleShot(key, node, false));
        node.addEventListener("blur", stopHoverCycle);
        node.addEventListener("click", (e) => {
          e.preventDefault();
          const wasHovering = hoverTimer !== null;
          showConsoleShot(key, node, true);
          if (wasHovering) scheduleCycle();
        });
        node.addEventListener("keydown", (e) => {
          if (e.key === "Enter" || e.key === " ") {
            e.preventDefault();
            showConsoleShot(key, node, true);
          }
        });
      } else if (REPO_LINKS[key]) {
        const info = REPO_LINKS[key];
        node.dataset.modcoWired = "repo";
        node.setAttribute("role", "link");
        node.setAttribute("tabindex", "0");
        node.setAttribute("aria-label", `Open ${info.title} on GitHub`);

        const openRepo = () => {
          window.open(info.url, "_blank", "noopener,noreferrer");
        };
        node.addEventListener("mouseenter", () => showRepoPreview(info, node));
        node.addEventListener("focus", () => showRepoPreview(info, node));
        node.addEventListener("mouseleave", scheduleHideRepoPreview);
        node.addEventListener("blur", scheduleHideRepoPreview);
        node.addEventListener("click", (e) => {
          e.preventDefault();
          if (isTouchOnly && (preview.hidden || activeRepoTitle !== info.title)) {
            showRepoPreview(info, node);
            return;
          }
          openRepo();
        });
        node.addEventListener("keydown", (e) => {
          if (e.key === "Enter" || e.key === " ") {
            e.preventDefault();
            openRepo();
          }
        });
      }
    });
    return true;
  }

  wireNodes();
  const mo = new MutationObserver(() => {
    wireNodes();
  });
  mo.observe(hub, { childList: true, subtree: true });
}

function initThemeSync() {
  const STORAGE_KEY = "modco-theme";
  const mq = window.matchMedia("(prefers-color-scheme: dark)");
  const root = document.documentElement;
  const buttons = Array.from(document.querySelectorAll("[data-theme-set]"));

  function readPref() {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      if (saved === "light" || saved === "dark" || saved === "system") return saved;
    } catch (_) {}
    return "system";
  }

  let themeFadeTimer = null;

  function applyTheme(pref, animate) {
    const isDark = pref === "dark" || (pref === "system" && mq.matches);
    const resolved = isDark ? "dark" : "light";
    const changed = root.dataset.theme !== resolved;

    if (animate && changed && !window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      if (themeFadeTimer !== null) clearTimeout(themeFadeTimer);
      root.classList.add("is-theme-switching");
      themeFadeTimer = setTimeout(() => {
        root.classList.remove("is-theme-switching");
        themeFadeTimer = null;
      }, 260);
    }

    root.dataset.themePref = pref;
    root.dataset.theme = resolved;
    root.dataset.tone = resolved;

    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute("content", isDark ? "#0e1014" : "#f5f4f0");

    buttons.forEach((btn) => {
      btn.setAttribute("aria-pressed", btn.dataset.themeSet === pref ? "true" : "false");
    });

    if (window.tasteBackgrounds && typeof window.tasteBackgrounds.detect === "function") {
      window.tasteBackgrounds.detect();
    }
    document.querySelectorAll(".dg").forEach((el) => {
      const c = (getComputedStyle(el).color.match(/[\d.]+/g) || [0, 0, 0]).map(Number);
      const darkGround = (0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]) / 255 > 0.5;
      el.dataset.ground = darkGround ? "dark" : "light";
    });
  }

  buttons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const pref = btn.dataset.themeSet || "system";
      try {
        localStorage.setItem(STORAGE_KEY, pref);
      } catch (_) {}
      applyTheme(pref, true);
    });
  });

  mq.addEventListener("change", () => {
    if (readPref() === "system") applyTheme("system", true);
  });

  window.addEventListener("storage", (e) => {
    if (e.key === STORAGE_KEY) applyTheme(readPref(), true);
  });

  applyTheme(readPref(), false);
}

initThemeSync();
hydrateStats();
hydrateReleases();
initScreenTabs();
initModCoHub();
