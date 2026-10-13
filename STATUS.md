# AUREN — STATUS (mis à jour à chaque livraison)

**Version : v3.13** · **Tests : 215/217 verts** (0 warning ; les 2 restants
sont un problème d'environnement NuGet du bac à sable, pas une
régression — voir "Bloqué" ci-dessous) · **Capacités : ~72 / 326 (~22 %)
+ 119-130 codé et testé en entier (bloqué uniquement par l'app OAuth que
l'utilisateur doit créer pour un test en conditions réelles)**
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

## Testé sur une vraie machine (machine réelle)
- Ollama local (palier `local-ollama`) : OK
- UI d'onboarding (Preview → Execute → Receipt → Undo) : OK
- Palette de commandes (Ctrl+K), paramètres (Kill Switch), accueil adaptatif : vérifiés par `curl` réel dans ce bac à sable ; reste à confirmer en navigateur réel sur une vraie machine (clavier/lecteur d'écran)

## Bloqué (honnêtement hors de portée sans aide)
| Bloc | Pourquoi |
|---|---|
| Audio / voix (034-051) | pas de micro/matériel dans le bac à sable |
| Windows natif (083-096) | bac à sable = Linux ; à tester en PowerShell |
| Navigateur automatisé (104-110) | pas de paquet d'automatisation |
| Analyse de code AST (116, 118) | demande Roslyn (NuGet bloqué ici) |
| Mémoire sémantique (071, 080) | demande des embeddings |
| Email / calendrier (119-130), test en conditions réelles | tout le code (OAuth + lecture/écriture) est écrit et testé avec de faux appels HTTP (voir ci-dessous) ; tester contre un vrai compte Google/Microsoft demande l'app OAuth réelle de l'utilisateur |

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
1. **Email/calendrier (119-130)** : tout le code est livré (OAuth +
   lister/lire/envoyer des emails + lire/créer des événements) et testé
   avec de faux appels HTTP ; la seule chose qui reste est un test en
   conditions réelles, qui attend l'app OAuth que l'utilisateur doit créer chez
   Google et/ou Microsoft (voir "À faire côté utilisateur").
2. **Windows natif (083-096)** : je code, l'utilisateur teste en PowerShell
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

## Email/calendrier — scaffolding OAuth (2026-10-13, nouveau projet `Auren.EmailCalendar`)

Capacités 119-130, **OAuth + lecture/écriture, code complet**. Nouveau
projet `src/Auren.EmailCalendar/` + `tests/Auren.EmailCalendar.Tests/`
(20/20 verts), câblé dans `Auren.AcceptanceRunner` (8e suite). Pas
encore câblé dans `Auren.Core/Program.cs` : le construire pour de vrai
demande les `client_id`/`client_secret` des apps OAuth que l'utilisateur doit
créer (Google Cloud Console + portail Microsoft Entra) — sans ça il n'y
a rien de réel à connecter ; voir "Bloqué" et "À faire côté utilisateur".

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
- **Pour activer l'email/calendrier (119-130)** : créer une app OAuth
  chez Google (Google Cloud Console → identifiants OAuth 2.0, scopes
  Gmail + Calendar) et/ou Microsoft (portail Entra → inscription d'app,
  scopes Mail + Calendars), puis fournir `client_id`/`client_secret`/
  `redirect_uri` — à ce moment je peux câbler `EmailCalendarConnectionManager`
  dans `Program.cs` et construire la couche lecture/écriture réelle.
