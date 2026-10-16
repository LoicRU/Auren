# AUREN — STATUS (mis à jour à chaque livraison)

**Version : v3.16** · **Tests : 9/10 suites vertes** (seul échec :
`Auren.Contracts.Tests`, problème d'environnement pré-existant du bac à
sable, pas une régression — voir "Bloqué" ci-dessous) · **Capacités :
~76 / 326 (~23 %) + 119-130 (Google) confirmé en conditions 100% réelles
sur une vraie machine le 2026-10-16 (Microsoft reste optionnel/non configuré) +
086/087/091/092 (Windows natif, premier lot) codé et testé le
2026-10-16, partiellement vérifié en conditions réelles dans ce bac à
sable (process réels), reste la partie Win32 pure (fenêtre active, focus,
lock/sleep/restart/shutdown) à confirmer sur une vraie machine sur sa vraie machine
Windows.**
Détail historique, bugs et décisions : voir `README.md`.

## Terminé
| Domaine | Capacités |
|---|---|
| Fondations sécurité/infra (P0) | 001, 006-030 |
| Onboarding UI web + matériel | 031, 032, 033 |
| UI avancée (palette, paramètres, accueil adaptatif) | 131, 132, 133 |
| Context Engineering | 052, 054-062, 079, 081, 082 |
| Model Router + Tool Calling (Anthropic, Ollama) | 063-068 |
| Mémoire | 069, 070, 072-074, 076-078 |
| Fichiers | 097-103 |
| Outils dev | 111-115, 117 |
| Email/calendrier, OAuth + lecture/écriture (119-130) | code complet et testé ; voir section dédiée ci-dessous |
| Windows natif, premier lot (086, 087, 091, 092) | code complet et testé ; voir section dédiée ci-dessous |

## Testé sur une vraie machine (machine réelle)
- Ollama local (palier `local-ollama`) : OK
- UI d'onboarding (Preview → Execute → Receipt → Undo) : OK
- Palette de commandes (Ctrl+K), paramètres (Kill Switch), accueil adaptatif : vérifiés par `curl` réel dans ce bac à sable ; reste à confirmer en navigateur réel sur une vraie machine (clavier/lecteur d'écran)
- **Email/calendrier Google (119-130), 2026-10-16** : test 100% réel sur une vraie machine. Problème rencontré et résolu en cours de route : Google renvoyait
  `invalid_scope` tant que son compte n'était pas ajouté manuellement à la
  liste "Utilisateurs tests" de l'écran de consentement OAuth (statut
  "Test", obligatoire même pour le propriétaire du projet). Une fois
  ajouté : connexion OAuth réelle réussie (`connect result: success=True`),
  lecture réelle de 5 messages dans sa boîte Gmail
  (`real inbox read: success=True messages=5`), lecture réelle d'1
  événement dans son Google Agenda
  (`real calendar read: success=True events=1`). Microsoft (119-130) pas
  encore testé — OAuth app pas encore créée côté utilisateur, reste optionnel.

## Bloqué (honnêtement hors de portée sans aide)
| Bloc | Pourquoi |
|---|---|
| Audio / voix (034-051) | pas de micro/matériel dans le bac à sable |
| Windows natif, reste du lot (083-085, 088-090, 093-096) | 086/087/091/092 faits (voir section dédiée) ; reste vision écran/OCR/redaction (083-085), gestion fenêtres/multi-écrans/volume/alimentation (088-090) et sécurité avancée (Privilege Broker, Windows Hello, Secure Desktop, multi-session, 093-096) |
| Navigateur automatisé (104-110) | pas de paquet d'automatisation |
| Analyse de code AST (116, 118) | demande Roslyn (NuGet bloqué ici) |
| Mémoire sémantique (071, 080) | demande des embeddings |
| Email / calendrier Microsoft (119-130) | code écrit et testé avec de faux appels HTTP, comme Google ; app OAuth Microsoft pas encore créée par l'utilisateur (optionnel) |

**Nouveau constat d'environnement (2026-10-13, ce run) :** deux tests de
`Auren.DevTools.Tests` (`build diagnostics nominal` et
`...refusal-analog`) échouent dans ce bac à sable précis — ils compilent
un vrai mini-projet .csproj jetable dans `/tmp`, et sa restauration NuGet
échoue (`NU1101 Microsoft.NETCore.App.Ref introuvable dans
/usr/lib/dotnet/library-packs`) alors que les packs existent réellement
sous `/usr/lib/dotnet/packs/`. Confirmé indépendant de ce qui a été
livré ici (`git status` : aucun fichier sous `Auren.DevTools` touché).
Pas encore confirmé pré-existant via `git stash` comme le bug Ollama —
à vérifier si ça persiste dans une future session avant de le traiter
comme un fait durable du bac à sable.

## Prochaines étapes (par ordre)
1. **Email/calendrier Google (119-130)** : fait et confirmé en
   conditions 100% réelles sur une vraie machine (2026-10-16). Microsoft reste
   optionnel, pas encore configuré côté utilisateur.
2. **Windows natif (083-096)** : 086/087/091/092 faits (voir section
   dédiée). Reste à tester sur une vraie machine sur sa vraie machine Windows
   (fenêtre active, focus, lock/sleep/restart/shutdown — la partie
   `System.Diagnostics.Process` de 087/092 est elle déjà vérifiée pour de
   vrai dans ce bac à sable). Puis continuer avec 088-090 (gestion
   fenêtres/multi-écrans, volume, alimentation), 093-096 (sécurité) et
   083-085 (vision écran, OCR, redaction).
3. **Explorer 140-326** : jamais lues en détail (Marketplace, Platform Adapters, Cross-device…)

## Audit d'optimisation des tokens (2026-10-13, cinq passes, vérifié par exécution réelle)
Voir `docs/audits/token-optimization-audit.md` (détail complet, par
finding B-1 à B-11) et `...-benchmarks.md`. SDK .NET 8.0.130 installé
dans le bac à sable (`dotnet-install.sh`, sans root). `dotnet build
Auren.sln` : 0 warning, 0 erreur. 7 projets de test : **194/194 vert,
0 échec** (contre ~177/178 avant cet audit).

**Passe 5 — première vraie économie de tokens mesurée (B-11)** :
`ContextBuilder` résumait des blocs via un vrai appel modèle sur la seule
base d'un seuil par bloc, sans vérifier si le budget global en avait
réellement besoin. Le contenu brut est maintenant essayé une fois contre
le budget réel (même fonction déjà testée) ; s'il tient déjà, c'est la
réponse finale, zéro appel de résumé. Mesuré avant/après sur le même
programme (`git stash` isolé) : **5 appels résumeur → 0** dans la démo
pipeline, **12 → 7 événements routeur** au total. Comportement inchangé
(mêmes tests) quand le contenu ne tient réellement pas.

Faits et vérifiés par exécution réelle : `CLAUDE.md` (racine) ; plafond
déterministe sur `read_file` (B-1) ; instrumentation du cache Anthropic
(B-5) ; `HierarchicalSummarizer` sépare son instruction fixe (cacheable)
de son contenu (B-6 — gain réel probablement nul aujourd'hui, le préfixe
est sous le seuil minimal documenté par Anthropic ~1024-2048 tokens, mais
câblage correct pour plus tard) ; `ModelRouter` ne jetait plus les
compteurs de tokens réels avant de répondre (B-7) ; le seul point
d'intégration réel (`Program.cs`) ne branchait jamais son
`TokenAnalyticsCollector` sur le routeur — 1 événement enregistré avant,
12 après, même exécution (B-8) ; infrastructure de tarification réelle
par type de token (entrée/sortie/cache), sans tarif inventé — `CostUsd`
vient maintenant de `ModelProviderProfile.Pricing` quand configuré,
sinon explicitement `Unknown` plutôt qu'un `0` trompeur (B-9) ; un retry
qui ne pouvait jamais réussir (clé API manquante) a été supprimé,
mesuré 2 tentatives → 1 (B-10, 2 tests existants corrigés en
conséquence après une régression détectée et réparée).

Documenté sans être câblé artificiellement : `ContextTierClassifier` et
`ToolResultCompressor` sont écrits et **testés en isolation**, mais aucun
appelant réel ne les invoque — câbler le premier exigerait un contrat
mémoire non spécifié, le second suppose une boucle multi-tours qui
n'existe pas encore.

**Bug pré-existant, hors périmètre, non corrigé** : `OllamaProvider`
plante sur un cas de cancellation réseau propre à ce bac à sable
(connexion à un port fermé qui expire au lieu d'être refusée) —
confirmé pré-existant via `git stash`, documenté dans l'audit.

## Windows natif — premier lot (2026-10-16, nouveau projet `Auren.Windows`)

Capacités **086** (détection fenêtre active), **087** (ouverture/focus/
fermeture d'application), **091** (verrouillage/veille/redémarrage/
arrêt) et **092** (inspection/arrêt sécurisé de processus) — les plus
mécaniques du groupe 083-096 (manuel section "Windows"), choisies en
premier pour éviter la complexité COM du contrôle de volume (089) et les
enjeux de sécurité profonds de 093-096 (Privilege Broker, Windows Hello,
Secure Desktop, multi-session), traités séparément plus tard. Nouveau
projet `src/Auren.Windows/` + `tests/Auren.Windows.Tests/` (11/11 verts),
câblé dans `Auren.AcceptanceRunner` (9e suite) et dans
`Auren.Core/Program.cs` (grants `windows:window`/`windows:power`/
`windows:process` + bloc de démo).

- `WindowInterop` / `SystemPowerInterop` : P/Invoke direct vers
  user32.dll / powrprof.dll / advapi32.dll (pas de SDK, NuGet bloqué ici),
  marqués `[SupportedOSPlatform("windows")]`. `ExitWindowsEx` (redémarrer/
  éteindre) active d'abord `SeShutdownPrivilege` sur le jeton du process
  courant via `AdjustTokenPrivileges` — sans ça l'appel échoue
  silencieusement (`ERROR_PRIVILEGE_NOT_HELD`) ; pas une élévation admin
  permanente, juste ce privilège précis pour cet appel.
- `WindowsNativeGateway.IsWindowsPlatform` : propriété taguée
  `[SupportedOSPlatformGuard("windows")]` pour que l'analyseur de
  compatibilité de plateforme comprenne qu'elle garde les mêmes appels
  que `OperatingSystem.IsWindows()` — sans ça, `dotnet build` sortait
  6 warnings CA1416 malgré un code correct (le champ `_isWindows` seul
  n'est pas reconnu comme garde par l'analyseur). `dotnet build Auren.sln`
  reste à 0 warning, 0 erreur après coup.
- `ProcessControl` (partagé par 087 fermeture et 092 arrêt) : contrairement
  au reste de ce projet, **pas** réservé à Windows — `System.Diagnostics.
  Process` est réellement cross-platform dans .NET, donc testé pour de
  vrai dans ce bac à sable Linux (vrai process lancé, listé, terminé),
  pas seulement vérifié via un chemin `platform_not_supported`. "Arrêt
  sécurisé" = `CloseMainWindow` gracieux d'abord, `Kill` forcé seulement
  si demandé explicitement — jamais l'inverse ; testé explicitement
  (`allowForce=false` sur un process sans fenêtre principale ne le tue
  pas).
- Sur système non-Windows, les méthodes purement Win32 (fenêtre active,
  focus, lock/sleep/restart/shutdown) retournent un échec honnête
  `platform_not_supported` plutôt que de planter ou prétendre avoir
  réussi — vérifié par exécution réelle dans ce bac à sable : `active
  window: success=False ... platform_not_supported`, alors que `process
  list: success=True count=59` et `open+terminate round-trip:
  success=True forced=True` fonctionnent réellement ici aussi.
- `Lock`/`Sleep`/`Restart`/`Shutdown` ne sont **jamais** appelés
  automatiquement dans le bloc de démo de `Program.cs` — même règle que
  `send_email`/`create_event` pour l'email/calendrier : un vrai
  redémarrage ou une vraie mise en veille à chaque `dotnet run` serait un
  effet de bord inacceptable, pas une démo.

**Reste à faire pour une vérification 100% réelle** : l'utilisateur doit lancer
`dotnet run --project src/Auren.Core` sur sa vraie machine Windows et
confirmer que `active window` et le focus fonctionnent (déjà vérifié
honnêtement en échec ici faute de Windows) ; `list`/`open`/`terminate`
processus sont eux déjà vérifiés pour de vrai dans ce bac à sable.
`Lock`/`Sleep`/`Restart`/`Shutdown` ne sont pas démontrés automatiquement
(effets de bord réels) — à tester manuellement par l'utilisateur s'il le souhaite,
pas via le programme de démo.

## Email/calendrier — scaffolding OAuth (2026-10-13, nouveau projet `Auren.EmailCalendar`)

Capacités 119-130, **OAuth + lecture/écriture, code complet**. Nouveau
projet `src/Auren.EmailCalendar/` + `tests/Auren.EmailCalendar.Tests/`
(20/20 verts), câblé dans `Auren.AcceptanceRunner` (8e suite).

**Mise à jour 2026-10-16 : câblé dans `Auren.Core/Program.cs`.** L'utilisateur a
créé l'app OAuth Google (Cloud Console, scopes `gmail.readonly` +
`gmail.send` + `calendar`) et posé `GOOGLE_OAUTH_CLIENT_ID`/
`GOOGLE_OAUTH_CLIENT_SECRET`/`GOOGLE_OAUTH_REDIRECT_URI` dans son
`~/.bashrc` (Microsoft pas encore fait, reste `provider_not_configured`
proprement, comme prévu). `Program.cs` construit maintenant
`EmailCalendarConnectionManager` + `EmailCalendarGateway` pour de vrai
(même "guide me" pattern que `ANTHROPIC_API_KEY`), avec deux grants
`PolicyEngine` ajoutés (`emailcal:{Google,Microsoft}:*` et
`vault:emailcal/*` — la seconde barrière indépendante du coffre-fort,
oubliée au premier passage et corrigée après un vrai test qui l'a
révélée par `policy_denied: no_matching_grant`). Un bloc de démo
construit la vraie URL d'autorisation Google et attend un code collé au
clavier (`Console.ReadLine`, sauté si vide) ; seules les lectures
(inbox, événements) sont démontrées automatiquement, jamais
send_email/create_event (pas d'effet de bord réel à chaque `dotnet
run`). Vérifié par exécution réelle avec un client_id/secret factice :
policy + vault + construction de l'URL OAuth tous corrects, échec
honnête en `not_found` tant qu'aucun token n'est stocké. Suite
d'acceptance complète relancée après ce changement : toujours 7/8
suites vertes (même échec pré-existant `Auren.Contracts.Tests`, rien de
nouveau cassé).

**Reste à faire pour un test en conditions 100% réelles** : l'utilisateur doit
lancer `dotnet run --project src/Auren.Core` sur sa machine, ouvrir
l'URL imprimée dans un vrai navigateur, se connecter avec son compte
Google, et coller le code reçu — c'est la seule étape qui ne peut pas
être faite depuis ce bac à sable (pas de navigateur réel ici).

- `IOAuthProvider` (interface commune) + `GoogleOAuthProvider` +
  `MicrosoftOAuthProvider` : vrais appels HTTP vers les endpoints OAuth2
  documentés de chaque fournisseur (`oauth2.googleapis.com/token`,
  `login.microsoftonline.com/common/oauth2/v2.0/token`), pas de SDK
  (NuGet bloqué ici) — même approche que `AnthropicCloudProvider`.
  `client_id`/`client_secret` manquants → échec honnête
  `provider_not_configured`, jamais une exception.
- `EmailCalendarConnectionManager` : démarre le flot (`StartConnect`),
  échange le code contre des jetons et les stocke (`CompleteConnectAsync`),
  les rafraîchit de façon transparente avant expiration
  (`GetValidAccessTokenAsync`), et déconnecte (`Disconnect`). Chaque
  action passe par le Policy Engine (ressource `emailcal:{fournisseur}:{compte}`)
  **et** par le coffre-fort de secrets existant pour le stockage du
  jeton (ressource `vault:emailcal/...` — barrière indépendante, même
  principe que `FileScopePolicy` + Policy Engine dans `FileGateway`).
  Chaque requête est explicitement taguée `FreezeCategory.Network` :
  le mode zero-cloud (`EmergencyFreeze`) bloque donc ces appels
  exactement comme il bloque déjà les providers de modèle cloud —
  vérifié par un test dédié, pas supposé.
- Les jetons (access + refresh) sont stockés chiffrés dans
  `SecretsVault` sous `emailcal/{fournisseur}/{compte}/tokens` ; jamais
  `client_id`/`client_secret` eux-mêmes, qui restent de la
  configuration fournie à la construction.
- `IEmailCalendarOperations` (interface commune) + `GoogleEmailCalendarOperations`
  (Gmail API + Google Calendar API) + `MicrosoftEmailCalendarOperations`
  (Microsoft Graph) : lister/lire l'inbox, envoyer un email, lister/créer
  des événements — vrais appels HTTP, pas de SDK. Particularités d'API
  réelles gérées, pas simplifiées : Gmail n'expose sujet/expéditeur
  qu'en 2 appels (liste puis détail par message, pas un raccourci de ce
  code) ; l'envoi Gmail encode le message en RFC 2822 puis base64url
  (`raw`) ; Microsoft Graph renvoie 202 sans corps sur `sendMail` (pas
  d'id de message possible, documenté dans `SendEmailResult.MessageId`) ;
  les événements Graph sont lus avec l'en-tête `Prefer:
  outlook.timezone="UTC"` pour éviter d'interpréter une heure locale
  inconnue comme UTC par erreur.
- `EmailCalendarGateway` : point d'entrée unique (`ListInboxAsync`,
  `SendEmailAsync`, `ListUpcomingEventsAsync`, `CreateEventAsync`).
  Obtient d'abord un jeton valide via `EmailCalendarConnectionManager`,
  puis une autorisation Policy Engine **spécifique à l'action demandée**
  (`list_inbox`/`send_email`/`list_events`/`create_event`) — un grant
  couvrant la lecture d'inbox n'autorise pas implicitement l'envoi
  d'email, vérifié par un test dédié. Lectures en risque Medium,
  écritures en High, même convention que `FileGateway`.

## Palette de commandes (131) — bug corrigé (2026-10-13)

La palette (Ctrl+K) restait affichée en permanence, dès le chargement de
la page, superposée au contenu. Cause réelle : `style.css` définissait
`.command-palette { display: flex; ... }` sans règle `[hidden]`
correspondante — en CSS, une règle d'auteur l'emporte toujours sur la
feuille de style par défaut du navigateur (`[hidden] { display: none }`),
même sans plus grande spécificité, car l'origine est départagée avant la
spécificité. Donc que `closePalette()` mette l'attribut `hidden` à
`true` (Échap, Ctrl+K) ou qu'il soit déjà présent dans le HTML au
chargement, l'élément restait visuellement affiché. Corrigé en ajoutant
`.command-palette[hidden] { display: none; }` juste après dans
`src/Auren.Onboarding/wwwroot/style.css`. Vérifié en relançant le vrai
serveur ASP.NET Core de `Auren.Onboarding` et en confirmant par `curl`
que le CSS corrigé est bien servi — pas de test automatisé navigateur
possible ici (hors de portée du bac à sable, voir plus haut).

## À faire côté utilisateur
- Remplacer le repo par le dernier zip, puis commit/push
- (Optionnel) définir `ANTHROPIC_API_KEY` pour activer les paliers cloud
- (Optionnel) configurer de vrais tarifs Anthropic datés et sourcés dans
  `ModelProviderProfile.Pricing` pour que `CostUsd` cesse d'être `Unknown`
  sur les appels cloud réels
- (Optionnel, non lié à cet audit) `OllamaProvider` : le bug de
  cancellation ci-dessus mérite un vrai fix, mais est hors périmètre ici.
- **Email/calendrier (119-130)** : Google fait et confirmé en
  conditions 100% réelles (voir section dédiée plus haut). Microsoft
  reste optionnel (même marche à suivre, voir `docs/setup-manual.md`)
  si l'utilisateur veut aussi connecter un compte Microsoft.
- **Voix/audio (034-051)** : décision prise — whisper.cpp + Piper,
  local/offline, rien à créer côté utilisateur pour l'instant (voir
  `docs/setup-manual.md`, section 2).
- **Windows natif (086/087/091/092)** : rien à configurer — lancer
  `dotnet run --project src/Auren.Core` sur sa machine Windows et vérifier
  dans les logs que `active window` et `focus` réussissent pour de vrai
  (ils échouent honnêtement en `platform_not_supported` dans ce bac à
  sable Linux). `Lock`/`Sleep`/`Restart`/`Shutdown` ne sont pas démontrés
  automatiquement (effets de bord réels sur sa machine) ; à tester
  manuellement s'il le souhaite.
