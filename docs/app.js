(() => {
  const header = document.getElementById("site-header");
  const syncHeader = () => {
    header.classList.toggle("is-scrolled", window.scrollY > 12);
  };
  syncHeader();
  window.addEventListener("scroll", syncHeader, { passive: true });

  const SCREENS = {
    mods: {
      src: "assets/screens/game-mods.png",
      alt: "ModDeck Game Mods list with category, system type, region, version, and status filters",
      title: "Filter mods across every column",
      desc: "Narrow the library by category, game name, CEX or DEX system type, mod type, region, version, and install status.",
      dual: false,
    },
    details: {
      src: "assets/screens/mono-game-mod-details.png",
      alt: "ModDeck Mod Details modal showing creator, version, archive list, and Install Latest button",
      title: "Inspect files and install directly",
      desc: "Review system type, author, version history, and included archives before downloading or installing straight to your console.",
      dual: false,
    },
    pkg: {
      src: "assets/screens/pkg-store.png",
      alt: "ModDeck PlayStation 3 PKG Store listing games, avatars, themes, DLCs, and demos",
      title: "Browse PlayStation 3 packages",
      desc: "Filter PlayStation 3 games, DLCs, demos, themes, and avatars by category, modified date, and installation state.",
      dual: false,
    },
    homebrew: {
      src: "assets/screens/homebrew.png",
      alt: "ModDeck PlayStation 3 Homebrew library listing applications, games, and emulators",
      title: "Find homebrew applications and utilities",
      desc: "Explore CEX, DEX, and HEN homebrew tools, save utilities, fan controllers, and retro loaders in a clean tabular view.",
      dual: false,
    },
    trainers: {
      src: "assets/screens/trainers.png",
      alt: "ModDeck Xbox 360 Trainers library listing game names, Title IDs, and Aurora dashboard support",
      title: "Search Xbox 360 game trainers",
      desc: "Look up Aurora trainers by game title or Title ID with fast filter controls and clean row alignment.",
      dual: false,
    },
    xbox: {
      src: "",
      alt: "",
      title: "Resign saves and manage XUIDs",
      desc: "Built-in Xbox 360 tools let you resign save profiles and look up or apply XUID values without leaving the app.",
      dual: true,
    },
  };

  const screenTabs = [...document.querySelectorAll('[role="tab"][data-screen]')];
  const viewport = document.getElementById("screen-viewport");
  const screenImg = document.getElementById("screen-img");
  const dualDialogs = document.getElementById("dual-dialogs");
  const screenTitle = document.getElementById("screen-title");
  const screenDesc = document.getElementById("screen-desc");
  const panelStage = document.getElementById("panel-stage");

  const activateScreen = (tab) => {
    const key = tab.dataset.screen;
    const item = SCREENS[key];
    if (!item) return;

    screenTabs.forEach((t) => {
      const active = t === tab;
      t.setAttribute("aria-selected", active ? "true" : "false");
      t.tabIndex = active ? 0 : -1;
    });
    panelStage.setAttribute("aria-labelledby", tab.id);

    viewport.classList.add("is-switching");
    window.setTimeout(() => {
      if (item.dual) {
        screenImg.hidden = true;
        dualDialogs.hidden = false;
      } else {
        dualDialogs.hidden = true;
        screenImg.hidden = false;
        screenImg.src = item.src;
        screenImg.alt = item.alt;
      }
      screenTitle.textContent = item.title;
      screenDesc.textContent = item.desc;
      viewport.classList.remove("is-switching");
    }, 90);
  };

  const bindTablistKeys = (tabs, onSelect) => {
    tabs.forEach((tab, idx) => {
      tab.addEventListener("click", () => onSelect(tab));
      tab.addEventListener("keydown", (e) => {
        let next = null;
        if (e.key === "ArrowRight") next = tabs[(idx + 1) % tabs.length];
        else if (e.key === "ArrowLeft") next = tabs[(idx - 1 + tabs.length) % tabs.length];
        else if (e.key === "Home") next = tabs[0];
        else if (e.key === "End") next = tabs[tabs.length - 1];
        if (next) {
          e.preventDefault();
          next.focus();
          onSelect(next);
        }
      });
    });
  };

  bindTablistKeys(screenTabs, activateScreen);

  const COMMANDS = {
    selfcheck: `git clone https://github.com/alyxdeburca/moddeck.git
cd moddeck

docker run --rm -e ArisenToolsetVersion=4.14.0 -e ARISEN_CONFIG=SelfCheck \\
  -u "$(id -u):$(id -g)" -v "$PWD:/work" -v "$PWD/scripts:/scripts:ro" \\
  -w /work mono:6.12 bash /scripts/inner-mono-selfcheck.sh`,
    release: `docker run --rm -e ArisenToolsetVersion=4.14.0 -e ARISEN_CONFIG=Release \\
  -u "$(id -u):$(id -g)" -v "$PWD:/work" -v "$PWD/scripts:/scripts:ro" \\
  -w /work mono:6.12 bash /scripts/inner-mono-selfcheck.sh

docker run --rm -v "$PWD:/work" -v "$PWD/scripts:/scripts:ro" \\
  mono:6.12 bash /scripts/run-in-mono.sh Release --smoke`,
  };

  const cmdTabs = [...document.querySelectorAll('[role="tab"][data-cmd]')];
  const cmdPanel = document.getElementById("cmd-panel");
  const cmdCode = document.getElementById("cmd-code");
  const copyBtn = document.getElementById("copy-cmd");

  const activateCmd = (tab) => {
    const key = tab.dataset.cmd;
    if (!COMMANDS[key]) return;
    cmdTabs.forEach((t) => {
      const active = t === tab;
      t.setAttribute("aria-selected", active ? "true" : "false");
      t.tabIndex = active ? 0 : -1;
    });
    cmdPanel.setAttribute("aria-labelledby", tab.id);
    cmdCode.textContent = COMMANDS[key];
    copyBtn.textContent = "Copy";
  };

  bindTablistKeys(cmdTabs, activateCmd);

  copyBtn.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(cmdCode.textContent);
      copyBtn.textContent = "Copied";
      window.setTimeout(() => {
        copyBtn.textContent = "Copy";
      }, 1600);
    } catch {
      copyBtn.textContent = "Copy failed";
    }
  });
})();
