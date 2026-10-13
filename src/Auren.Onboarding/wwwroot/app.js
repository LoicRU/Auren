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

refreshStatus();
