# À faire manuellement par l'utilisateur — OAuth email/calendrier (119-130) et voix/audio (034-051)

Ce document ne couvre que les deux blocs qui demandent une action de ta
part en dehors de Claude Code. Le reste de l'état du projet est dans
`STATUS.md` (racine), pas ici.

## 1. Email/calendrier (119-130) — créer les apps OAuth

Le code est déjà écrit et testé (20/20, faux appels HTTP). Il ne manque
que de vrais identifiants OAuth pour pouvoir le câbler dans
`Program.cs` et le tester en conditions réelles. Tu peux faire l'un des
deux fournisseurs, ou les deux — pas besoin des deux pour commencer.

### 1.1 Google (Gmail + Google Calendar)

1. Va sur [Google Cloud Console](https://console.cloud.google.com/)
   et crée un projet (ou réutilise un projet existant).
2. **Activer les APIs** : dans "APIs & Services" → "Library", active :
   - `Gmail API`
   - `Google Calendar API`
3. **Écran de consentement OAuth** ("OAuth consent screen") :
   - Type "External" si tu testes avec ton propre compte Gmail perso,
     "Internal" si tu as un Google Workspace.
   - Renseigne un nom d'app, un email de contact. Pas besoin de
     validation Google pour un usage perso/test (mode "Testing").
   - Ajoute ton propre compte Gmail comme "Test user" si tu restes en
     mode Testing (sinon Google bloque la connexion).
4. **Créer les identifiants** ("Credentials" → "Create Credentials" →
   "OAuth client ID") :
   - Type d'application : **Web application**.
   - Redirect URI : une URL que l'app pourra recevoir en callback,
     par exemple `http://localhost:5080/oauth/google/callback`
     (adapte le port à celui que tu utilises réellement — dis-le moi
     pour que le code s'aligne dessus).
5. Google te donne un **Client ID** et un **Client Secret**. Garde-les
   de côté (voir section 1.3, ne les mets jamais en clair dans un
   message ou un fichier commité).
6. Scopes nécessaires (déjà prévus dans le code) :
   - `https://www.googleapis.com/auth/gmail.readonly` (lire l'inbox)
   - `https://www.googleapis.com/auth/gmail.send` (envoyer un email)
   - `https://www.googleapis.com/auth/calendar` (lire/créer des événements)

### 1.2 Microsoft (Outlook/Exchange + calendrier via Microsoft Graph)

1. Va sur le [portail Microsoft Entra](https://entra.microsoft.com/)
   (anciennement Azure AD) → "App registrations" → "New registration".
2. Nom de l'app, type de compte ("Accounts in any organizational
   directory and personal Microsoft accounts" si tu veux pouvoir
   utiliser un compte Outlook/Hotmail perso), Redirect URI de type
   **Web** : `http://localhost:5081/oauth/microsoft/callback` (port
   5081, pas 5080 — ce dernier est déjà utilisé par Google dans le code).
3. Une fois l'app créée :
   - "Certificates & secrets" → "New client secret" → copie la valeur
     tout de suite (elle n'est affichée qu'une fois).
   - "API permissions" → "Add a permission" → "Microsoft Graph" →
     "Delegated permissions" → ajoute :
     - `Mail.Read`
     - `Mail.Send`
     - `Calendars.ReadWrite`
     - `offline_access` (nécessaire pour obtenir un refresh token)
4. Récupère le **Application (client) ID** (page "Overview" de l'app)
   et le **Client secret** créé à l'étape précédente.

### 1.3 Comment me transmettre ces identifiants

Le code suit déjà le même principe que `ANTHROPIC_API_KEY` dans
`Program.cs` (lu depuis une variable d'environnement, jamais en dur
dans un fichier commité, jamais logué). Même logique prévue ici :

- `GOOGLE_OAUTH_CLIENT_ID`, `GOOGLE_OAUTH_CLIENT_SECRET`,
  `GOOGLE_OAUTH_REDIRECT_URI`
- `MICROSOFT_OAUTH_CLIENT_ID`, `MICROSOFT_OAUTH_CLIENT_SECRET`,
  `MICROSOFT_OAUTH_REDIRECT_URI`

**Ne les colle pas directement dans le chat.** Le plus simple :
mets-les dans ton `~/.bashrc` / `~/.zshrc` (ou un fichier `.env` non
commité, déjà le cas pour `ANTHROPIC_API_KEY` si tu en as un) sur ta
machine, et dis-moi juste "c'est fait, les variables sont posées" —
je câblerai `EmailCalendarConnectionManager` dans `Program.cs` pour
qu'il les lise, sans jamais les voir ni les loguer.

---

## 2. Voix / audio (034-051) — décidé : whisper.cpp + Piper, local/offline

Décision prise le 2026-10-16 : pas de fournisseur cloud, pas de clé
API à créer pour ce bloc. On utilise deux outils GitHub, compilés et
exécutés localement :

- **STT (reconnaissance vocale)** :
  [whisper.cpp](https://github.com/ggerganov/whisper.cpp) — portage
  C++ de Whisper, tourne 100% offline.
- **TTS (synthèse vocale)** :
  [Piper](https://github.com/rhasspy/piper) — aussi local/offline.

Les deux sont appelés depuis .NET via `Process.Start` (binaire
compilé, pas de SDK, pas de NuGet — même principe que les appels HTTP
bruts d'`AnthropicCloudProvider`). Comme ce sont des processus locaux
et non des appels réseau, ils n'ont rien à voir avec le filtre
`EmergencyFreeze` (zero-cloud) : pas de contournement possible à
surveiller, ils ne passent simplement jamais par ce chemin.

**Mise à jour 2026-10-19 : fait et confirmé par exécution réelle dans ce
bac à sable** — compilé whisper.cpp pour de vrai, téléchargé un modèle
(`ggml-base.bin`) et la voix française Piper (`fr_FR-siwis-medium`),
câblé dans `Auren.Core`/`Auren.Audio` (capacités `stt_transcribe`/
`tts_synthesize`, même mécanisme que `system_ping`). Testé réellement :
synthèse → vrai fichier `.wav`, transcription → vrai texte, aller-retour
complet à travers la pile IPC/Policy Engine (voir `STATUS.md`, section
"Voix/audio — 034-051").

### 2.1 Ce qu'il te reste à faire, sous Windows

Les binaires/modèles vivent dans `vendor/` à la racine du dépôt — gros,
spécifiques à l'OS, jamais committés (`.gitignore`). Ceux compilés ici
sont du Linux, inutilisables chez toi ; il faut les refaire sous Windows
(une seule fois) :

1. **whisper.cpp** : nécessite CMake et un compilateur C++ (Visual
   Studio avec le workload "Développement Desktop en C++", ou juste les
   "Build Tools for Visual Studio" si tu ne veux pas l'IDE complet).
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
   (ou `build/bin/whisper-cli.exe` selon le générateur CMake utilisé —
   dis-moi lequel une fois fait, j'ajusterai `VendorPaths.cs` si besoin,
   ou pose directement `AUREN_WHISPER_BIN` dans ton environnement avec
   le vrai chemin).
2. **Piper** (pas de compilation, un binaire prêt à l'emploi) :
   télécharge `piper_windows_amd64.zip` depuis
   [la release GitHub](https://github.com/rhasspy/piper/releases/tag/2023.11.14-2),
   dézippe dans `vendor/piper/`.
   ```powershell
   mkdir vendor\piper-voices\fr_FR-siwis-medium
   curl -L -o vendor\piper-voices\fr_FR-siwis-medium\fr_FR-siwis-medium.onnx https://huggingface.co/rhasspy/piper-voices/resolve/main/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx
   curl -L -o vendor\piper-voices\fr_FR-siwis-medium\fr_FR-siwis-medium.onnx.json https://huggingface.co/rhasspy/piper-voices/resolve/main/fr/fr_FR/siwis/medium/fr_FR-siwis-medium.onnx.json
   ```
3. Lance `dotnet run --project tools/Auren.AcceptanceRunner` — la suite
   `Auren.Audio.Tests` (10e) devrait passer à 6/6 si les deux binaires
   sont au bon endroit. Si un chemin par défaut ne correspond pas chez
   toi, quatre variables d'environnement existent pour le surcharger
   explicitement (même "guide me" pattern que `ANTHROPIC_API_KEY`) :
   `AUREN_WHISPER_BIN`, `AUREN_WHISPER_MODEL`, `AUREN_PIPER_BIN`,
   `AUREN_PIPER_VOICE`.

**Ce qu'il faudra valider chez toi ensuite, avec du vrai matériel** :
- Capture micro en direct (pas de micro ici).
- Lecture haut-parleur en direct (pas de haut-parleur ici).

---

## Résumé — ce qui bloque sur toi, dans l'ordre

| # | Action | Bloque quoi |
|---|---|---|
| 1 | Créer l'app OAuth Google (Cloud Console) | Lecture/envoi email + calendrier Google |
| 2 | Créer l'app OAuth Microsoft (portail Entra) | Lecture/envoi email + calendrier Outlook |
| 3 | Poser les variables d'environnement correspondantes sur ta machine | Je câble `Program.cs` dès que tu me dis "fait" |
| 4 | Compiler whisper.cpp + télécharger Piper sous Windows (section 2.1) | Confirme la voix (034-051) chez toi — déjà fait et testé côté bac à sable |
