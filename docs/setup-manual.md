# Guide d'installation — OAuth email/calendrier (119-130) et voix/audio (034-051)

Ces deux blocs demandent une configuration manuelle sur la machine qui
fait tourner AUREN : des identifiants OAuth pour l'email/calendrier, et
des moteurs vocaux locaux pour la voix. L'état général du projet est dans
[`STATUS.md`](../STATUS.md).

## 1. Email/calendrier (119-130) — créer les apps OAuth

Le code est écrit et testé (20/20, avec de faux appels HTTP). Il ne lui
manque que de vrais identifiants OAuth pour fonctionner en conditions
réelles. Un seul fournisseur suffit pour commencer.

### 1.1 Google (Gmail + Google Calendar)

1. Ouvrir la [Google Cloud Console](https://console.cloud.google.com/)
   et créer un projet (ou en réutiliser un).
2. **Activer les APIs** : dans "APIs & Services" → "Library", activer :
   - `Gmail API`
   - `Google Calendar API`
3. **Écran de consentement OAuth** ("OAuth consent screen") :
   - Type "External" pour un compte Gmail personnel, "Internal" pour un
     Google Workspace.
   - Renseigner un nom d'app et un email de contact. Aucune validation
     Google n'est nécessaire pour un usage personnel (mode "Testing").
   - En mode Testing, ajouter son propre compte comme "Test user" :
     sinon Google refuse la connexion (`invalid_scope`), même pour le
     propriétaire du projet.
4. **Créer les identifiants** ("Credentials" → "Create Credentials" →
   "OAuth client ID") :
   - Type d'application : **Web application**.
   - Redirect URI : `http://localhost:5080/oauth/google/callback`
     (valeur par défaut du code ; une autre URL se configure via
     `GOOGLE_OAUTH_REDIRECT_URI`).
5. Google fournit un **Client ID** et un **Client Secret** : à garder
   hors de tout fichier commité (voir 1.3).
6. Scopes utilisés par le code :
   - `https://www.googleapis.com/auth/gmail.readonly` (lire la boîte de réception)
   - `https://www.googleapis.com/auth/gmail.send` (envoyer un email)
   - `https://www.googleapis.com/auth/calendar` (lire/créer des événements)

### 1.2 Microsoft (Outlook/Exchange + calendrier via Microsoft Graph)

1. Ouvrir le [portail Microsoft Entra](https://entra.microsoft.com/)
   (anciennement Azure AD) → "App registrations" → "New registration".
2. Nom de l'app, type de compte ("Accounts in any organizational
   directory and personal Microsoft accounts" pour accepter un compte
   Outlook/Hotmail personnel), Redirect URI de type **Web** :
   `http://localhost:5081/oauth/microsoft/callback` (port 5081, le 5080
   étant utilisé par Google).
3. Une fois l'app créée :
   - "Certificates & secrets" → "New client secret" → copier la valeur
     immédiatement (elle n'est affichée qu'une fois).
   - "API permissions" → "Add a permission" → "Microsoft Graph" →
     "Delegated permissions" → ajouter :
     - `Mail.Read`
     - `Mail.Send`
     - `Calendars.ReadWrite`
     - `offline_access` (nécessaire pour obtenir un refresh token)
4. Récupérer l'**Application (client) ID** (page "Overview" de l'app)
   et le **Client secret** créé à l'étape précédente.

### 1.3 Fournir les identifiants à AUREN

Comme `ANTHROPIC_API_KEY`, les identifiants sont lus depuis des
variables d'environnement : jamais en dur dans un fichier commité,
jamais écrits dans les logs.

- `GOOGLE_OAUTH_CLIENT_ID`, `GOOGLE_OAUTH_CLIENT_SECRET`,
  `GOOGLE_OAUTH_REDIRECT_URI`
- `MICROSOFT_OAUTH_CLIENT_ID`, `MICROSOFT_OAUTH_CLIENT_SECRET`,
  `MICROSOFT_OAUTH_REDIRECT_URI`

Les définir dans le profil du shell (`~/.bashrc`, `~/.zshrc`, variables
d'environnement utilisateur sous Windows) ou dans un fichier `.env` non
commité (déjà ignoré par `.gitignore`). `Auren.Core` les lit au
démarrage (sans jamais écrire leur valeur) ; si elles sont absentes, le
fournisseur concerné répond `provider_not_configured`. Les deux
`*_REDIRECT_URI` sont facultatives : par défaut, le code utilise les
URLs indiquées en 1.1 et 1.2.

---

## 2. Voix / audio (034-051) — whisper.cpp + Piper, local et hors ligne

Aucun fournisseur cloud ni clé API pour ce bloc : deux outils open
source, compilés et exécutés localement.

- **STT (reconnaissance vocale)** :
  [whisper.cpp](https://github.com/ggerganov/whisper.cpp), portage C++
  de Whisper, 100 % hors ligne.
- **TTS (synthèse vocale)** :
  [Piper](https://github.com/rhasspy/piper), lui aussi local.

Les deux sont appelés depuis .NET via `Process.Start` (binaire compilé,
pas de SDK, pas de NuGet). Ce sont des processus locaux, pas des appels
réseau : le mode zero-cloud (`EmergencyFreeze`) ne les concerne pas.

Validé par exécution réelle sous Linux : synthèse → vrai fichier `.wav`,
transcription → vrai texte, aller-retour complet à travers la pile
IPC/Policy Engine (voir `STATUS.md`, section "Voix/audio — 034-051").

### 2.1 Installer les moteurs

Les binaires et modèles vivent dans `vendor/` à la racine du dépôt :
gros, spécifiques à l'OS, jamais committés (`.gitignore`). À faire une
fois par machine.

1. **whisper.cpp** : nécessite CMake et un compilateur C++ (sous
   Windows : Visual Studio avec le workload "Développement Desktop en
   C++", ou les "Build Tools for Visual Studio").
   ```powershell
   cd vendor
   git clone --depth 1 https://github.com/ggerganov/whisper.cpp.git
   cd whisper.cpp
   cmake -B build
   cmake --build build --config Release
   mkdir models
   curl -L -o models/ggml-base.bin https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin
   ```
   Le binaire attendu est `vendor/whisper.cpp/build/bin/Release/whisper-cli.exe`
   sous Windows, ou `build/bin/whisper-cli` selon le générateur CMake.
   Si le chemin diffère, définir `AUREN_WHISPER_BIN`.
2. **Piper** (binaire prêt à l'emploi) : télécharger l'archive de sa
   plateforme (`piper_windows_amd64.zip`, `piper_linux_x86_64.tar.gz`…)
   depuis [la release GitHub](https://github.com/rhasspy/piper/releases/tag/2023.11.14-2)
   et l'extraire dans `vendor/piper/`, puis la voix française. La
   révision `v1.0.0` des voix est épinglée exprès : les fichiers plus
   récents de la branche `main` ne sont plus compatibles avec ce binaire
   Piper (« Phonemes must be one codepoint ») :
   ```powershell
   mkdir vendor\piper-voices\fr_FR-siwis-medium
   curl -L -o vendor\piper-voices\fr_FR-siwis-medium\fr_FR-siwis-medium.onnx https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx
   curl -L -o vendor\piper-voices\fr_FR-siwis-medium\fr_FR-siwis-medium.onnx.json https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx.json
   ```
3. Lancer `dotnet run --project tools/Auren.AcceptanceRunner` : la suite
   `Auren.Audio.Tests` passe à 6/6 quand les deux moteurs sont trouvés.
   Pour des emplacements non standard, quatre variables d'environnement
   surchargent les chemins par défaut : `AUREN_WHISPER_BIN`,
   `AUREN_WHISPER_MODEL`, `AUREN_PIPER_BIN`, `AUREN_PIPER_VOICE`.

Pas encore couverts, faute de matériel de test : la capture micro et la
lecture haut-parleur en direct.

---

## Résumé

| # | Action | Active |
|---|---|---|
| 1 | Créer l'app OAuth Google (Cloud Console) | Lecture/envoi d'emails + calendrier Google |
| 2 | Créer l'app OAuth Microsoft (portail Entra) | Lecture/envoi d'emails + calendrier Outlook |
| 3 | Définir les variables d'environnement correspondantes | L'utilisation de ces comptes par `Auren.Core` |
| 4 | Compiler whisper.cpp et installer Piper (section 2.1) | La voix (034-051) |
