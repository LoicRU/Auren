// Capability 031: state transitions below are driven by what's actually
// happening (a real fetch in flight, a real error caught), never by a
// decorative animation loop. "listening" is never set active — this
// demo has no microphone wired up, and faking that state would be
// exactly what the manual forbids.

const liveRegion = document.getElementById('live-region');

function setState(name) {
  document.querySelectorAll('.state').forEach(el => el.classList.remove('active'));
  const el = document.querySelector(`.state[data-state="${name}"]`);
  if (el) el.classList.add('active');
  liveRegion.textContent = `État : ${name}`;
}

function correlationId() {
  return crypto.randomUUID();
}

async function refreshStatus() {
  try {
    const res = await fetch('/api/status');
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();
    document.getElementById('status-core').textContent = data.coreOnline ? 'en ligne' : 'hors ligne';
    document.getElementById('status-killswitch').textContent = data.killSwitchEngaged ? 'ENGAGÉ' : 'non engagé';
    document.getElementById('status-grants').textContent = data.activeGrantCount;
    document.getElementById('status-cpu').textContent = data.hardware.logicalProcessorCount;
    document.getElementById('status-memory').textContent = `${data.hardware.availableMemoryMb} Mo`;
    document.getElementById('status-os').textContent = data.hardware.osDescription;
    document.getElementById('status-apikey').textContent = data.anthropicKeyConfigured ? 'configurée' : 'non configurée';
    setState('reasoning');
    setTimeout(() => setState(''), 400);
  } catch (err) {
    // A real fetch failure is a real "offline" state — not a guess.
    setState('offline');
    document.getElementById('status-core').textContent = 'injoignable';
  }
}

let lastPreviewHash = null;

document.getElementById('btn-preview').addEventListener('click', async () => {
  const content = document.getElementById('content-input').value;
  setState('reasoning');
  try {
    const res = await fetch('/api/onboarding/preview', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content, correlationId: correlationId() })
    });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();
    lastPreviewHash = data.previousHash;

    document.getElementById('diff-section').hidden = false;
    document.getElementById('diff-output').textContent = data.unifiedDiff || (data.isNewFile ? '(nouveau fichier — tout le contenu est un ajout)' : '(aucune différence)');
    document.getElementById('btn-execute').disabled = false;
    setState('confirming');
  } catch (err) {
    setState('error');
    document.getElementById('diff-output').textContent = `Erreur : ${err.message}`;
  }
});

document.getElementById('btn-execute').addEventListener('click', async () => {
  const content = document.getElementById('content-input').value;
  setState('acting');
  try {
    const res = await fetch('/api/onboarding/execute', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content, previousHash: lastPreviewHash, correlationId: correlationId() })
    });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();

    document.getElementById('receipt-section').hidden = false;
    document.getElementById('receipt-output').textContent = JSON.stringify(data, null, 2);
    document.getElementById('btn-execute').disabled = true;
    setState(data.success ? 'confirming' : 'error');
    setTimeout(() => setState(''), 800);
    refreshStatus();
  } catch (err) {
    setState('error');
    document.getElementById('receipt-section').hidden = false;
    document.getElementById('receipt-output').textContent = `Erreur : ${err.message}`;
  }
});

document.getElementById('btn-undo').addEventListener('click', async () => {
  setState('acting');
  try {
    const res = await fetch('/api/onboarding/undo', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ correlationId: correlationId() })
    });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();

    document.getElementById('receipt-section').hidden = false;
    document.getElementById('receipt-output').textContent = JSON.stringify(data, null, 2);
    if (data.success) document.getElementById('content-input').value = data.restoredContent ?? '';
    setState(data.success ? 'confirming' : 'error');
    setTimeout(() => setState(''), 800);
  } catch (err) {
    setState('error');
    document.getElementById('receipt-output').textContent = `Erreur : ${err.message}`;
  }
});

// Capability 133, accueil adaptatif: the banner text reflects whatever
// /api/onboarding/current actually reports right now — a fresh install
// (no file yet) and a returning session (file already exists) get
// genuinely different copy, and a returning session's textarea is
// pre-filled with the real current content instead of starting blank.
async function adaptHome() {
  const banner = document.getElementById('home-banner');
  const text = document.getElementById('home-banner-text');
  try {
    const res = await fetch('/api/onboarding/current?correlationId=' + correlationId());
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();
    banner.hidden = false;
    if (data.exists) {
      text.textContent = 'Bon retour — un fichier de bienvenue existe déjà. Son contenu actuel est rechargé ci-dessous ; modifiez-le et prévisualisez pour continuer.';
      document.getElementById('content-input').value = data.content ?? '';
    } else {
      text.textContent = 'Premier démarrage : aucun fichier de bienvenue n\'existe encore. Tapez un texte ci-dessous et cliquez sur « Prévisualiser » pour le créer réellement.';
    }
  } catch (err) {
    banner.hidden = true; // no banner rather than a misleading guess about first-run state
  }
}

// Capability 132, paramètres: reflects the real KillSwitch state from
// /api/settings, never a locally-held guess — re-fetched after every
// engage/resume so the panel always shows what the backend actually did.
async function refreshSettings() {
  try {
    const res = await fetch('/api/settings');
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const data = await res.json();
    const stateEl = document.getElementById('settings-killswitch-state');
    const detailEl = document.getElementById('settings-killswitch-detail');
    stateEl.textContent = data.killSwitchEngaged ? 'ENGAGÉ' : 'non engagé';
    detailEl.textContent = data.killSwitchEngaged
      ? `Engagé par ${data.engagedBy ?? '?'} : ${data.reason ?? '(aucune raison fournie)'}`
      : '';
    document.getElementById('btn-killswitch-engage').disabled = data.killSwitchEngaged;
    document.getElementById('btn-killswitch-resume').disabled = !data.killSwitchEngaged;
  } catch (err) {
    document.getElementById('settings-killswitch-state').textContent = 'injoignable';
  }
}

async function setKillSwitch(engage) {
  setState('acting');
  try {
    const reason = engage ? (prompt('Raison de l\'engagement du Kill Switch :') || 'Engagé depuis les paramètres') : null;
    const res = await fetch('/api/settings/killswitch', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ engage, reason, correlationId: correlationId() })
    });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    setState('confirming');
    setTimeout(() => setState(''), 600);
    await refreshSettings();
    await refreshStatus();
  } catch (err) {
    setState('error');
  }
}

document.getElementById('btn-killswitch-engage').addEventListener('click', () => setKillSwitch(true));
document.getElementById('btn-killswitch-resume').addEventListener('click', () => setKillSwitch(false));

// Capability 131, palette de commandes: every entry calls the exact same
// function its on-page button or control uses — no separate, parallel
// action path that could drift out of sync with the real UI.
const commands = [
  { label: 'Rafraîchir l\'état du système', run: () => refreshStatus() },
  { label: 'Prévisualiser le contenu actuel', run: () => document.getElementById('btn-preview').click() },
  { label: 'Confirmer et exécuter (si une prévisualisation est prête)', run: () => document.getElementById('btn-execute').click() },
  { label: 'Annuler la dernière écriture', run: () => document.getElementById('btn-undo').click() },
  { label: 'Aller au champ de contenu', run: () => document.getElementById('content-input').focus() },
  { label: 'Ouvrir les paramètres (Kill Switch)', run: () => document.getElementById('settings-heading').scrollIntoView({ block: 'start' }) },
  { label: 'Engager le Kill Switch', run: () => setKillSwitch(true) },
  { label: 'Désengager le Kill Switch', run: () => setKillSwitch(false) },
];

const palette = document.getElementById('command-palette');
const paletteInput = document.getElementById('command-palette-input');
const paletteList = document.getElementById('command-palette-list');
let paletteActiveIndex = 0;
let lastFocusedBeforePalette = null;

function renderPaletteList(filterText) {
  const query = filterText.trim().toLowerCase();
  const matches = commands.filter(c => c.label.toLowerCase().includes(query));
  paletteList.innerHTML = '';
  matches.forEach((cmd, i) => {
    const li = document.createElement('li');
    li.textContent = cmd.label;
    li.setAttribute('role', 'option');
    li.id = `command-option-${i}`;
    if (i === paletteActiveIndex) li.classList.add('active');
    li.addEventListener('click', () => runCommand(cmd));
    paletteList.appendChild(li);
  });
  return matches;
}

function runCommand(cmd) {
  closePalette();
  cmd.run();
}

function openPalette() {
  lastFocusedBeforePalette = document.activeElement;
  palette.hidden = false;
  paletteActiveIndex = 0;
  paletteInput.value = '';
  renderPaletteList('');
  paletteInput.focus();
}

function closePalette() {
  palette.hidden = true;
  if (lastFocusedBeforePalette) lastFocusedBeforePalette.focus();
}

document.addEventListener('keydown', (e) => {
  const isPaletteShortcut = (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k';
  if (isPaletteShortcut) {
    e.preventDefault();
    palette.hidden ? openPalette() : closePalette();
    return;
  }
  if (!palette.hidden && e.key === 'Escape') {
    e.preventDefault();
    closePalette();
  }
});

paletteInput.addEventListener('input', () => {
  paletteActiveIndex = 0;
  renderPaletteList(paletteInput.value);
});

paletteInput.addEventListener('keydown', (e) => {
  const matches = renderPaletteList(paletteInput.value);
  if (e.key === 'ArrowDown') {
    e.preventDefault();
    paletteActiveIndex = Math.min(paletteActiveIndex + 1, matches.length - 1);
    renderPaletteList(paletteInput.value);
  } else if (e.key === 'ArrowUp') {
    e.preventDefault();
    paletteActiveIndex = Math.max(paletteActiveIndex - 1, 0);
    renderPaletteList(paletteInput.value);
  } else if (e.key === 'Enter') {
    e.preventDefault();
    if (matches[paletteActiveIndex]) runCommand(matches[paletteActiveIndex]);
  }
});

refreshSettings();
adaptHome();
