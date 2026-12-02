# Conventions UI — AUREN

Toute future interface (web ou autre) doit suivre ce fichier. Palette
« Terre cuite », tokens définis dans `src/Auren.Onboarding/wwwroot/tokens.css`.

## Variables

| Variable | Clair | Sombre |
|---|---|---|
| `--bg` | `#F5F4EE` | `#1F1E1C` |
| `--surface` | `#FFFFFF` | `#2A2825` |
| `--text` | `#1F1E1D` | `#F1EEE6` |
| `--text-secondary` | `#6B6A64` | `#A19D91` |
| `--border` | `#E3DFD3` | `#3A3732` |
| `--border-strong` | `#CFCABB` | `#4D4A43` |
| `--accent` | `#BD5A39` | `#D97757` |
| `--accent-hover` | `#A84E30` | `#E58A6B` |
| `--on-accent` | `#FFFFFF` | `#1F1E1C` |
| `--accent-tint` | `#F3DFD5` | `#4A2E24` |
| `--accent-text` | `#7A3320` | `#F2C3B0` |
| `--danger` | `#A32D2D` | `#F09595` |
| `--danger-bg` | `#FCEBEB` | `#501313` |
| `--success` | `#3B6D11` | `#97C459` |
| `--success-bg` | `#EAF3DE` | `#173404` |
| `--warning` | `#854F0B` | `#EF9F27` |
| `--warning-bg` | `#FAEEDA` | `#412402` |

Communes : `--font-sans`, `--font-voice`, `--font-mono`, `--radius` (8px),
`--radius-card` (12px), `--gap-sm` (8px), `--gap-md` (16px), `--gap-lg` (24px).

Le mode sombre s'active via `prefers-color-scheme: dark`, sauf si
`data-theme="light"` est posé sur `:root` ; `data-theme="dark"` force le
sombre indépendamment de la préférence système.

## Règles

- **Un seul accent par écran**, réservé à l'action principale (le bouton
  `.primary`). Jamais deux boutons accentués sur le même écran.
- **Serif pour la voix d'AUREN** (`--font-voice`) : titres, contenu
  prévisualisé/écrit par l'utilisateur. **Sans-serif** (`--font-sans`)
  pour le chrome d'interface : boutons, étiquettes, états, menus.
  **Monospace** (`--font-mono`) pour tout contenu technique/structuré
  (JSON, diff de code, raccourcis clavier).
- **Plat** : bordures fines (0,5px), coins arrondis (`--radius`/
  `--radius-card`), jamais d'ombre, jamais de dégradé, jamais d'emoji.
- Rouge (`--danger`) = erreur, vert (`--success`) = succès, ambre
  (`--warning`) = avertissement — jamais une couleur sémantique utilisée
  de façon décorative.
- Les six états système (écoute, réflexion, action, confirmation,
  erreur, hors ligne) sont **toujours visibles**, jamais masqués par
  défaut ; seuls les états réellement survenus s'allument. Un état sans
  mécanisme réel derrière (ex. écoute sans micro) reste visuellement
  barré/grisé, jamais présenté comme actif.
- Toute action sensible suit le cycle **Aperçu → Confirmer → Reçu →
  Annuler** — jamais d'exécution directe sans aperçu, jamais de reçu
  sans trace consultable, toujours un chemin d'annulation si l'action le
  permet.
- Un bouton désactivé explique pourquoi, **écrit à l'écran** (texte
  visible + `aria-describedby`), pas seulement par son apparence.
- Accessibilité : navigation clavier complète, focus toujours visible
  (`outline` 2px, offset 2px), régions `aria-live` pour les changements
  d'état, `prefers-reduced-motion` respecté, contraste AA minimum.
- Pas de dark patterns : pas de bouton d'annulation caché/minimisé, pas
  de minuterie artificielle, pas de texte culpabilisant sur un refus.
- Textes en français, **sentence case** (jamais de Title Case), sans
  point final sur les libellés courts (boutons, étiquettes, états). Les
  boutons commencent par un verbe. Jamais « veuillez », jamais « avec
  succès », jamais de point d'exclamation.
- Un message d'erreur dit **ce qui s'est passé**, puis **quoi faire** —
  jamais un code d'erreur brut seul.
