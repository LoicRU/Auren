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

**Ce qui est testable sans toi, dans le bac à sable** (vérifié :
accès réseau sortant OK vers github.com/huggingface.co, `gcc`/`g++`/
`make`/`git` présents) :
- Compiler whisper.cpp, télécharger un petit modèle, transcrire un
  fichier `.wav` existant → texte.
- Générer un `.wav` à partir d'un texte avec Piper.

**Ce qu'il faudra valider chez toi, avec du vrai matériel** :
- Capture micro en direct (pas de micro ici).
- Lecture haut-parleur en direct (pas de haut-parleur ici).

Rien à préparer de ton côté pour l'instant — je lance l'intégration
quand tu me donnes le feu vert, et je reviendrai avec ce qui reste à
tester chez toi une fois le code écrit.

---

## Résumé — ce qui bloque sur toi, dans l'ordre

| # | Action | Bloque quoi |
|---|---|---|
| 1 | Créer l'app OAuth Google (Cloud Console) | Lecture/envoi email + calendrier Google |
| 2 | Créer l'app OAuth Microsoft (portail Entra) | Lecture/envoi email + calendrier Outlook |
| 3 | Poser les variables d'environnement correspondantes sur ta machine | Je câble `Program.cs` dès que tu me dis "fait" |
| 4 | Choisir un fournisseur STT/TTS (ou confirmer "offline uniquement") | Débloque le travail sur la voix (034-051) |
