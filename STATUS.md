# AUREN — STATUS (mis à jour à chaque livraison)

**Version : v3.35** · **Tests : 10/11 suites vertes** (seul échec :
`Auren.Contracts.Tests`, problème pré-existant propre à l'environnement de développement, pas une régression — voir "Bloqué" ci-dessous) · **Capacités :
~96 / 326 (~29 %) + 119-130 (Google) confirmé en conditions 100% réelles
sur une vraie machine + 083-096, le groupe Windows natif complet (y compris 089
volume par application, maintenant confirmé lui aussi, voir section
dédiée) tous confirmés en conditions 100% réelles, à l'exception de
093/094 (jamais déclenchés automatiquement par design) + 325/322
(Platform Support Matrix, confirmée 16/16 sur Windows) + 248 (config
versioning) + 171/172 (Storage Map + doublons) + 178 (Personal CRM) +
185-188 (stats/dashboards) + 301/302 (kill switch plugin/modèle) + 165
(timeline sémantique) + 227 (plugin registry local), plage 140-326,
toute la liste proposée le 2026-10-19 livrée et confirmée en conditions
100% réelles sur une vraie machine Windows le même jour (9/9 suites
vertes hors l'échec pré-existant, Platform Support Matrix 16/16) + **034-051
(voix : STT whisper.cpp + TTS Piper), moteurs faits et confirmés par
exécution réelle dans l'environnement de développement (pas encore testés sur Windows ni
avec un vrai micro/haut-parleur), voir section dédiée**.
086-092, 095/096, et désormais **083-085 (capture d'écran, OCR, arbre
d'accessibilité)** tous confirmés en conditions 100% réelles sur une vraie machine Windows le 2026-10-16 — capture plein écran
`1536x960`, capture fenêtre active `1199x616`, OCR réel (`lines=40`),
arbre d'accessibilité réel (`root=Windows PowerShell enfantsRacine=2`),
le tout en moins d'1,5s après correction d'un vrai bug de deadlock (voir
plus bas). 093 (Privilege Broker) et 094 (Windows Hello) restent non
démontrés automatiquement (vrai prompt UAC / vraie demande biométrique)
— code et tests en isolation faits, pas encore déclenchés pour de vrai
par l'utilisateur, optionnel.
5 vrais bugs de portabilité trouvés et corrigés pendant les sessions de
test 086-092 et 083-085 (voir sections dédiées) : `sqlite3.dll` absent
de Windows, dossier `secrets/` jamais créé, exécutable enfant sans
`.exe`, deadlock du pipe stdout dans l'interop PowerShell (OCR/
accessibilité/Hello), et
`global.json` trop strict pour accepter le SDK réellement installé sur une vraie machine.**
Détail historique, bugs et décisions : voir `docs/JOURNAL.md`.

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
| Windows natif (083-096) | code complet et testé ; voir section dédiée ci-dessous |

## Testé sur une vraie machine (machine réelle)
- Ollama local (palier `local-ollama`) : OK
- UI d'onboarding (Preview → Execute → Receipt → Undo) : OK
- Palette de commandes (Ctrl+K), paramètres (Kill Switch), accueil adaptatif : vérifiés par `curl` réel dans l'environnement de développement ; reste à confirmer en navigateur réel sur une vraie machine (clavier/lecteur d'écran)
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
- **Windows natif (086-092), 2026-10-16, test 100% réel sur une vraie machine Windows.** Premier run sur une machine Windows jamais
  touchée par ce code — a mis au jour 4 vrais bugs de portabilité
  (jamais visibles dans l'environnement de développement Linux, voir section dédiée
  ci-dessous pour le détail), tous corrigés et reconfirmés avant que ça
  tourne enfin de bout en bout :
  `active window: success=True title="Windows PowerShell"
  process=WindowsTerminal`, `real window list: success=True count=151`,
  `real monitor list: success=True count=1`,
  `real master volume: success=True level=0.04 muted=False` (089, la
  seule partie totalement invérifiable depuis l'environnement de développement — a
  fonctionné du premier coup), `real active power profile: success=True
  profile=Work`, `real open+terminate round-trip: success=True
  forced=True`. Les 7 capacités 086-092 sont maintenant confirmées en
  conditions réelles, pas seulement testées en isolation ou dégradées
  honnêtement.
- **Windows natif (095/096), 2026-10-16, même run complet.** Même
  programme (`dotnet run --project src/Auren.Core` jusqu'à "Core running.
  Press Ctrl+C to stop.", sans crash) a aussi confirmé pour de vrai :
  `real desktop state: success=True desktop=Default secureOrLocked=False`
  et `real session list: success=True count=2`. 093 (Privilege Broker,
  vrai prompt UAC) et 094 (Windows Hello, vraie demande biométrique)
  restent volontairement non démontrés automatiquement — à tester
  manuellement par l'utilisateur s'il le souhaite.

## Bloqué (honnêtement hors de portée sans aide)
| Bloc | Pourquoi |
|---|---|
| Audio / voix (034-051), capture micro et lecture haut-parleur en direct uniquement | moteurs STT/whisper.cpp et TTS/Piper faits et confirmés réels (voir section dédiée) ; seuls le micro et le haut-parleur manquent dans l'environnement de développement |
| Windows natif, volume par application | 083-096 faits (voir section dédiée) ; reste seulement le volume par application (pas seulement global, 089) |
| Navigateur automatisé (104-110) | pas de paquet d'automatisation |
| Analyse de code AST (116, 118) | demande Roslyn (NuGet bloqué ici) |
| Mémoire sémantique (071, 080) | demande des embeddings |
| Email / calendrier Microsoft (119-130) | code écrit et testé avec de faux appels HTTP, comme Google ; app OAuth Microsoft pas encore créée par l'utilisateur (optionnel) |

**Nouveau constat d'environnement (2026-10-13, ce run) :** deux tests de
`Auren.DevTools.Tests` (`build diagnostics nominal` et
`...refusal-analog`) échouent dans cet environnement de développement précis — ils compilent
un vrai mini-projet .csproj jetable dans `/tmp`, et sa restauration NuGet
échoue (`NU1101 Microsoft.NETCore.App.Ref introuvable dans
/usr/lib/dotnet/library-packs`) alors que les packs existent réellement
sous `/usr/lib/dotnet/packs/`. Confirmé indépendant de ce qui a été
livré ici (`git status` : aucun fichier sous `Auren.DevTools` touché).
Pas encore confirmé pré-existant via `git stash` comme le bug Ollama —
à vérifier si ça persiste dans une future session avant de le traiter
comme un fait durable de l'environnement de développement.

## Prochaines étapes (par ordre)
1. **Email/calendrier Google (119-130)** : fait et confirmé en
   conditions 100% réelles sur une vraie machine (2026-10-16). Microsoft reste
   optionnel, pas encore configuré côté utilisateur.
2. **Windows natif (083-096), groupe fonctionnellement complet** :
   086-092, 095/096, 083-085, et 089 (volume par application) tous
   confirmés en conditions 100% réelles sur une vraie machine (2026-10-16, voir
   sections dédiées). 093 (Privilege Broker) et 094 (Windows Hello)
   codés/testés mais jamais déclenchés automatiquement par design (vrai
   prompt UAC / vraie demande biométrique), optionnel — à tester
   manuellement si l'utilisateur le souhaite un jour.
3. **Capacités 140-326** : manuel fourni par l'utilisateur le 2026-10-16
   (`manuel_140-326/`, hors de ce dépôt). Triage complet fait (fork
   dédié) : ~100-110 des 187 capacités sont réalisables dans l'environnement de développement. **325/322 (Platform Support Matrix), 248 (config versioning),
   171/172 (Storage Map + doublons), 178 (Personal CRM), 185-188
   (stats/dashboards), 301/302 (kill switch plugin/modèle), 165 (timeline
   sémantique) et 227 (plugin registry local) toutes livrées** (voir
   sections dédiées) — toute la liste proposée le 2026-10-19 est faite.
   Portée de chacune déduite du seul libellé (manuel non présent dans ce
   dépôt) — documenté explicitement comme tel dans chaque section du journal (`docs/JOURNAL.md`)
   dédiée. Prochaine liste à établir parmi les ~100-110
   capacités du triage initial encore non traitées.

## Optimisation des tokens (2026-10-13, cinq passes, vérifiée par exécution réelle)
Findings numérotés B-1 à B-11 (repris dans les noms de tests). SDK .NET
8.0.130. `dotnet build Auren.sln` : 0 warning, 0 erreur. 7 projets de
test : **194/194 vert, 0 échec** (contre ~177/178 avant ces passes).

**Passe 5 — première vraie économie de tokens mesurée (B-11)** :
`ContextBuilder` résumait des blocs via un vrai appel modèle sur la seule
base d'un seuil par bloc, sans vérifier si le budget global en avait
réellement besoin. Le contenu brut est maintenant essayé une fois contre
le budget réel (même fonction déjà testée) ; s'il tient déjà, c'est la
réponse finale, zéro appel de résumé. Mesuré avant/après sur le même
programme (`git stash` isolé) : **5 appels résumeur → 0** dans la démo
pipeline, **12 → 7 événements routeur** au total. Comportement inchangé
(mêmes tests) quand le contenu ne tient réellement pas.

Faits et vérifiés par exécution réelle : plafond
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
plante sur un cas de cancellation réseau propre à l'environnement de développement
(connexion à un port fermé qui expire au lieu d'être refusée) —
confirmé pré-existant via `git stash`.

## Windows natif — 086-096 (2026-10-16, nouveau projet `Auren.Windows`)

Capacités **086** (détection fenêtre active), **087** (ouverture/focus/
fermeture d'application), **088** (gestion fenêtres et multi-écrans),
**089** (contrôle volume — **global uniquement**, voir plus bas),
**090** (profils d'alimentation Gaming/Work/Idle), **091**
(verrouillage/veille/redémarrage/arrêt) et **092** (inspection/arrêt
sécurisé de processus) — 7 des 14 capacités du groupe 083-096 (manuel
section "Windows"). Restent 093-096 (Privilege Broker, Windows Hello,
Secure Desktop, multi-session) et 083-085 (vision écran, OCR, redaction),
traités séparément plus tard. Nouveau projet `src/Auren.Windows/` +
`tests/Auren.Windows.Tests/` (19/19 verts), câblé dans
`Auren.AcceptanceRunner` (9e suite) et dans `Auren.Core/Program.cs`
(grants `windows:window`/`windows:display`/`windows:volume`/
`windows:power`/`windows:process` + bloc de démo).

**089 (volume), portée volontairement réduite** : seul le volume global
est fait pour ce premier passage. Le contrôle par application
(`IAudioSessionManager2`/`IAudioSessionEnumerator`/`IAudioSessionControl2`/
`ISimpleAudioVolume`) ajouterait trois interfaces COM de plus, donc trois
fois plus de risque d'erreur d'ordre de vtable — et contrairement au
reste de ce projet, **rien dans `MasterVolumeInterop` n'est vérifiable
dans l'environnement de développement Linux**, même pas le chemin `platform_not_supported`
ne prouve que le chemin Windows réel fonctionne (les GUIDs et l'ordre des
méthodes COM viennent de mémoire des en-têtes Windows, jamais exécutés
ici). Priorité : confirmer sur une vraie machine que `GetMasterVolume`/
`SetMasterVolume`/`SetMasterMute` fonctionnent réellement avant d'ajouter
le contrôle par application.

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
  vrai dans l'environnement de développement Linux (vrai process lancé, listé, terminé),
  pas seulement vérifié via un chemin `platform_not_supported`. "Arrêt
  sécurisé" = `CloseMainWindow` gracieux d'abord, `Kill` forcé seulement
  si demandé explicitement — jamais l'inverse ; testé explicitement
  (`allowForce=false` sur un process sans fenêtre principale ne le tue
  pas).
- `WindowManagementInterop` (088) : `EnumWindows`/`EnumDisplayMonitors`/
  `MoveWindow` via P/Invoke direct ; ne liste que les fenêtres avec un
  titre non vide (le reste est presque toujours des fenêtres utilitaires
  internes à l'OS).
- `MasterVolumeInterop` (089, volume global) : interop COM minimal vers
  l'API Core Audio (`IMMDeviceEnumerator` -> `IMMDevice` ->
  `IAudioEndpointVolume`), activé via `Type.GetTypeFromCLSID` +
  `Activator.CreateInstance` plutôt qu'un `CoCreateInstance` P/Invoke
  manuel — pattern .NET standard pour l'activation COM, évite la gestion
  manuelle de pointeurs. Vtables déclarés dans l'ordre exact des en-têtes
  Windows (mmdeviceapi.h/endpointvolume.h) avec des méthodes placeholder
  pour les slots non appelés.
- `PowerProfileInterop` (090) : `PowerSetActiveScheme`/
  `PowerGetActiveScheme` (powrprof.dll) mappés sur les 3 GUIDs de schémas
  d'alimentation standards Windows (Performances élevées/Équilibré/
  Économie d'énergie) plutôt qu'un schéma personnalisé — décision prise le 2026-10-16.
- Sur système non-Windows, toutes les méthodes purement Win32/COM
  (fenêtre active, focus, fenêtres/écrans, volume, alimentation)
  retournent un échec honnête `platform_not_supported` plutôt que de
  planter ou prétendre avoir réussi — vérifié par exécution réelle dans l'environnement de développement pour 086/087/091 et, nouveau dans ce lot, pour
  088/089/090 aussi : `real window list: success=False ...
  platform_not_supported`, `real monitor list: success=False ...`, `real
  master volume: success=False ...`, `real active power profile:
  success=False ...` — tous confirmés sans exception. `process list:
  success=True count=73` et `open+terminate round-trip: success=True
  forced=True` continuent de fonctionner réellement ici aussi.
- `Lock`/`Sleep`/`Restart`/`Shutdown` (091) et, nouveau dans ce lot,
  `MoveApplicationWindow`/`SetMasterVolume`/`SetMasterMute`/
  `SetPowerProfile` (088/089/090) ne sont **jamais** appelés
  automatiquement dans le bloc de démo de `Program.cs` — même règle que
  `send_email`/`create_event` pour l'email/calendrier : déplacer une
  vraie fenêtre, changer le volume ou le plan d'alimentation réel de
  l'utilisateur à chaque `dotnet run` serait un effet de bord inacceptable, pas
  une démo. Seules les actions de lecture (`list`/`get`) sont démontrées
  automatiquement.

**Confirmé en conditions 100% réelles sur une vraie machine le 2026-10-16** (voir
aussi "Testé sur une vraie machine" plus haut) : `active window`, `window list`,
`monitor list`, `master volume` (089, invérifiable depuis l'environnement de développement) et `active power profile` fonctionnent tous réellement sur
Windows. Les actions d'écriture (`Lock`/`Sleep`/`Restart`/`Shutdown`,
`MoveApplicationWindow`, `SetMasterVolume`/`SetMasterMute`,
`SetPowerProfile`) restent volontairement non démontrées automatiquement
(effets de bord réels) — à tester manuellement par l'utilisateur s'il le
souhaite, pas via le programme de démo.

### 4 vrais bugs de portabilité trouvés pendant ce premier run Windows

Le code n'avait jamais tourné sur une vraie machine Windows avant cette itération — seulement dans l'environnement de développement Linux et, pour `DpapiMasterKeyProtector`/
chemins Windows en général, jamais exécuté du tout. Quatre bugs réels,
invisibles ici, ont été trouvés et corrigés en suivant l'utilisateur pas à pas :

1. **`global.json` trop strict** — épinglait exactement `8.0.130` sans
   `rollForward`, donc le SDK `8.0.426` installé par l'utilisateur via winget
   (bande de fonctionnalités différente, 1xx vs 4xx) était refusé en
   bloc. Fix : `"rollForward": "latestFeature"`.
2. **`NativeSqlite` — `sqlite3.dll` absent sur Windows** — la branche
   Windows du resolver n'essayait que `sqlite3.dll` (ce qu'un vrai
   déploiement packagé fournirait), jamais présent sur une machine de
   dev. Fix : fallback vers `winsqlite3.dll`, la copie SQLite intégrée à
   Windows depuis la version 10 1809 (System32, ABI-compatible).
3. **Dossier `secrets/` jamais créé** — `Directory.CreateDirectory(secretsDir)`
   manquait dans `Program.cs`, contrairement à `memoryDir` juste en
   dessous. Masqué dans l'environnement de développement parce que le dossier existait
   déjà depuis des dizaines de runs précédents partageant le même
   `bin/` — jamais un vrai run à froid avant celui de l'utilisateur.
4. **Exécutable enfant sans extension `.exe`** — `ChildExe()` construisait
   le chemin vers `Auren.SessionAgent`/`Auren.Audio`/`Auren.Tools` sans
   suffixe, correct sur Linux (apphost sans extension) mais refusé tel
   quel par Windows. Fix : `+ (OperatingSystem.IsWindows() ? ".exe" : "")`.

Plus un faux-positif non lié au code : **Smart App Control** (fonctionnalité
de sécurité Windows) bloquait l'exécution de `Auren.Core.dll` fraîchement
compilé avec `"Une stratégie de contrôle d'application a bloqué ce
fichier"` — l'utilisateur l'a désactivé dans les paramètres Windows, rien côté
code à corriger pour ça.

Chaque fix a été revérifié par la suite d'acceptance complète dans l'environnement de développement (toujours 9/10, même échec pré-existant) avant d'être
confirmé sur une vraie machine.

### 093-096 — Privilege Broker, Windows Hello, Secure Desktop, multi-session (2026-10-16)

Complète le groupe Windows natif à l'exception de la vision écran
(083-085, traitée séparément). 27/27 tests `Auren.Windows.Tests` (8
nouveaux). Démo automatique dans `Program.cs` limitée aux actions en
lecture seule (095/096, vérifiées honnêtement en `platform_not_supported`
dans l'environnement de développement) — **jamais** d'appel automatique à `RunElevated`
(093, déclencherait un vrai prompt UAC) ni
`RequestSensitiveActionVerification` (094, déclencherait une vraie
demande Windows Hello bloquante), même règle que `send_email`/
`create_event`/`Lock`/`Sleep` partout ailleurs dans ce bloc.

- **093 (Privilege Broker)** : `Process.Start` avec `Verb = "runas"` —
  déclenche le vrai prompt UAC Windows pour l'exécutable précis demandé,
  dans son propre process élevé ; AUREN lui-même ne tourne jamais en
  admin. Le refus de l'utilisateur sur le prompt (`Win32Exception`,
  code `ERROR_CANCELLED` 1223) est traité comme un refus propre, jamais
  une exception qui remonte.
- **094 (Windows Hello)** : l'API réelle
  (`Windows.Security.Credentials.UI.UserConsentVerifier`) est une classe
  **WinRT**, pas du COM classique — son interop brut exigerait de deviner
  des GUID d'interfaces génériques (`IAsyncOperation<T>` instancié) non
  vérifiables de mémoire avec confiance, bien plus fragile que le reste
  de ce projet (COM classique à GUID fixes comme Core Audio, 089).
  Décision prise : délègue l'appel WinRT à **PowerShell** via
  sa projection intégrée (`ContentType=WindowsRuntime`, technique
  standard documentée, pas de GUID à deviner) plutôt que réimplémenter
  une activation WinRT fragile en P/Invoke brut — même esprit que
  `DevCommandRunner` (lancer un process externe plutôt qu'une intégration
  fragile). Seul le résultat (vérifié/refusé/indisponible/...) traverse
  la frontière de process, jamais de donnée biométrique brute.
- **095 (comportement Secure Desktop / écran verrouillé)** : pas une
  fonctionnalité utilisateur en soi, mais une garde réutilisable par de
  futures capacités de simulation clavier/souris (aucune n'existe encore
  dans ce projet) — détecte si le bureau interactif courant est le
  bureau normal ("Default") ou un bureau différent (Secure Desktop d'un
  prompt UAC, écran de verrouillage) via
  `OpenInputDesktop`/`GetUserObjectInformationW`, la technique standard
  pour ça. Le manuel est explicite : "ne jamais simuler ou injecter des
  clics dans le Secure Desktop pour contourner une confirmation UAC" —
  cette classe est le moyen de le vérifier avant d'agir, pas une façon
  de le contourner.
- **096 (multi-session)** : énumération des sessions Windows réelles
  (console + Bureau à distance) via l'API Terminal Services
  (`WTSEnumerateSessionsW`/`WTSQuerySessionInformationW`, wtsapi32.dll)
  — flat C API bien documentée, pas de COM/WinRT ici contrairement à
  094.

**Confirmé en conditions 100% réelles sur une vraie machine le 2026-10-16** :
`desktop state` et `session list` (095/096, lecture seule, démontrées
automatiquement) — `real desktop state: success=True desktop=Default
secureOrLocked=False`, `real session list: success=True count=2`.
`RunElevated` (093) et `RequestSensitiveActionVerification`
(094) ne sont jamais démontrés automatiquement (vrai prompt UAC / vraie
demande Windows Hello) — à tester manuellement par l'utilisateur s'il le
souhaite.

### 083-085 — capture d'écran contrôlée, OCR, arbre d'accessibilité, redaction des zones privées (2026-10-16)

Complète le groupe Windows natif (083-096) — groupe entier maintenant
codé/testé. 38/38 tests `Auren.Windows.Tests` (11 nouveaux : 6 de
dégradation honnête/refus de policy comme d'habitude, et pour la première
fois dans ce groupe, **5 tests de correction réelle** sur la logique de
redaction et l'encodeur BMP, puisque ni l'un ni l'autre n'a besoin de
Windows — pur calcul sur un buffer de pixels déjà en mémoire).

- **083 (capture d'écran contrôlée)** : `ScreenCaptureInterop` — GDI
  classique (`BitBlt`/`PrintWindow`, user32.dll + gdi32.dll) plutôt que
  l'API moderne WinRT `Windows.Graphics.Capture` — décision prise le 2026-10-16 : pas de GUID à deviner, pas d'indicateur de partage
  d'écran à gérer. Capture plein écran virtuel (toutes les sorties
  physiques réunies, pas seulement l'écran primaire) via `BitBlt`, ou
  capture d'une fenêtre précise via `PrintWindow`
  (`PW_RENDERFULLCONTENT`, gère correctement le contenu accéléré
  matériellement qu'un `BitBlt` seul rate parfois). Buffer de pixels
  BGRA top-down, puis encodé en BMP non compressé écrit à la main
  (`BmpEncoder`, 54 octets d'en-têtes + pixels bruts) — aucune
  bibliothèque d'image, donc aucune dépendance NuGet.
- **084 (OCR + arbre d'accessibilité)** : deux chemins, mêmes décisions
  de risque que 094 (Windows Hello). `WindowsOcrInterop` délègue à
  PowerShell (`Windows.Media.Ocr.OcrEngine`, WinRT, même technique
  "Await" que Windows Hello) pour la vision pixel — utile quand l'arbre
  d'accessibilité n'est pas disponible (jeux, apps à rendu personnalisé).
  `WindowsAccessibilityInterop` délègue aussi à PowerShell mais via les
  assemblies **.NET Desktop classiques** déjà présentes sur toute machine
  Windows (`Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes`)
  plutôt qu'un interop COM brut vers `IUIAutomation` (vtable d'environ 80
  méthodes — risque bien plus élevé que tout le reste de ce projet).
  Profondeur de l'arbre bornée à [1, 6] côté C# avant l'appel — un arbre
  non borné sur une app complexe peut contenir des dizaines de milliers
  de nœuds.
- **085 (zones privées écran et redaction avant cloud)** : `ScreenPrivacyGuard`,
  deux gardes complémentaires appliquées par le gateway autour de 083 —
  (1) refus total si la fenêtre **cible** elle-même correspond au motif
  privé par défaut (mots de passe/gestionnaires de mots de passe
  courants : KeePass/Bitwarden/1Password/LastPass/Dashlane — liste de
  départ documentée, pas exhaustive), jamais une capture même partielle ;
  (2) pour une capture plein écran, noircissement des rectangles des
  **autres** fenêtres visibles qui correspondent au motif, pour qu'une
  fenêtre sensible ouverte en arrière-plan ne fuite pas dans une capture
  demandée pour autre chose. Réutilise la liste de fenêtres de 088
  (`WindowManagementInterop.ListWindows`) pour les rectangles. Les deux
  méthodes de capture refusent aussi tout appel si le Secure Desktop est
  actif (écran verrouillé/prompt UAC, détecté via 095) — jamais capturer
  ce qu'on s'interdit déjà de simuler des clics dans.
- Nouvelles ressources `windows:screen` (`capture_full`/
  `capture_active_window`), `windows:vision` (`ocr`), `windows:accessibility`
  (`get_tree`), toutes RiskLevel.High, câblées dans `Auren.Core/Program.cs`.

**Jamais démontrées automatiquement par défaut** dans le bloc de démo de
`Program.cs`, contrairement à 088/089/090/095/096 qui sont des lectures
tout aussi "non destructives" — une capture d'écran dumperait
littéralement tout ce qui est visible sur le bureau réel de l'utilisateur à
chaque `dotnet run`. Consentement explicite requis via la variable
d'environnement `AUREN_VISION_DEMO=1` (plus fiable que le prompt
interactif `Console.ReadLine`, abandonné après deux essais où il
revenait vide en moins d'une milliseconde — tampon d'entrée console
pollué par une frappe précédente, pas un bug du code lui-même).

**Confirmé en conditions 100% réelles sur une vraie machine le 2026-10-16** (même
run que 086-096 ci-dessus, avec `$env:AUREN_VISION_DEMO = "1"`) :
`capture plein ecran: success=True 1536x960 redacted=0`, `capture
fenetre active: success=True 1199x616`, `OCR ... success=True
lines=40`, `arbre d'accessibilite de 'Windows PowerShell': success=True
root=Windows PowerShell enfantsRacine=2`. Le premier essai a révélé un
vrai bug (deadlock, voir section dédiée ci-dessous) — une fois corrigé,
les quatre capacités se sont enchaînées en moins de 1,5 seconde.

### Bug trouvé pendant ce test : deadlock du pipe stdout dans l'interop PowerShell

`WindowsOcrInterop`/`WindowsAccessibilityInterop`/`WindowsHelloInterop`
appelaient `process.WaitForExit()` **avant** de lire
`RedirectStandardOutput` — erreur classique documentée par Microsoft :
si la sortie du script PowerShell dépasse le tampon du pipe OS (~4 Ko),
le processus bloque en écrivant tant que personne ne lit, donc ne sort
jamais, et `WaitForExit` attend tout le timeout (30s) pour rien. Invisible
avec Windows Hello (sortie minuscule, une ligne), mais a mordu pour de
vrai avec l'OCR d'une capture plein écran (JSON assez gros pour remplir
le tampon). Corrigé en démarrant `ReadToEndAsync()` sur stdout/stderr
avant `WaitForExit`, sur les trois classes par cohérence (pas seulement
celle qui avait mordu). 38/38 tests toujours verts après coup.

### 089 — volume par application (2026-10-16)

Complète 089 (le volume global, voir plus haut, étant confirmé réel sur une vraie machine le même jour). Trois interfaces COM de plus que le volume global —
`IAudioSessionManager2`/`IAudioSessionEnumerator`/
`IAudioSessionControl2`/`ISimpleAudioVolume` (nouveau fichier
`PerAppVolumeInterop.cs`) — mêmes GUIDs et techniques d'activation que
`MasterVolumeInterop` pour le device, mais le passage d'une session à
`IAudioSessionControl2`/`ISimpleAudioVolume` se fait par simple cast C#
(.NET déclenche un vrai QueryInterface COM dès que les deux interfaces
[ComImport] annoncent le bon IID sur le même objet).

- `ListAudioSessions` (lecture, action `list_sessions`) : énumère les
  sessions audio réelles (une par application qui joue/a joué du son),
  avec PID, volume et mute actuels ; filtre la session système (pid=0,
  sons globaux Windows) qui n'est pas une vraie application.
- `SetSessionVolume`/`SetSessionMute` (actions `set_session`/
  `mute_session`) : trouve la session par PID, retourne proprement
  `session_not_found` si aucune session active ne correspond (une
  application sans son actif/récent n'a simplement pas de session,
  pas une erreur).
- `ListAudioSessions` démontrée automatiquement dans `Program.cs`
  (lecture seule, comme `list_windows`/volume global) ;
  `SetSessionVolume`/`SetSessionMute` jamais appelés automatiquement,
  même règle que `SetMasterVolume`/`SetMasterMute`.
- 40/40 tests `Auren.Windows.Tests` (2 nouveaux : dégradation honnête +
  refus de policy, même limite que le volume global — rien ici n'est
  vérifiable dans l'environnement de développement Linux, vtables/GUIDs viennent de
  mémoire des en-têtes Windows).

**Confirmé en conditions 100% réelles sur une vraie machine le 2026-10-16** (run
Windows suivant) : `real per-app audio sessions: success=True count=4
error=none` — 4 sessions audio actives trouvées sur sa vraie machine.
Le groupe Windows natif (083-096) est donc maintenant entièrement
confirmé en conditions réelles, à l'exception de 093/094 (jamais
déclenchés automatiquement par design).

## 325 + 322 — Cross-platform Acceptance Harness + Platform Support Matrix (2026-10-16)

Première capacité de la plage 140-326 (manuel fourni par l'utilisateur,
`manuel_140-326/`, hors de ce dépôt). Formalise un pattern déjà réel :
`Auren.AcceptanceRunner` (030) tournait déjà, identique, sur ce Linux et
sur une vraie machine Windows, et le groupe 083-096 dégradait déjà
honnêtement en `platform_not_supported` hors Windows — mais "quelle
capacité marche sur quel OS" n'existait que sous forme de prose
transcrite à la main dans ce fichier après chaque run de l'utilisateur.

- `PlatformSupportMatrixBuilder` (`src/Auren.Windows/`) : registre
  déclaratif des 14 capacités Windows (083-096) avec, pour chacune, si
  elle dépend réellement de Win32/COM/WinRT ou non — vérifié en relisant
  `WindowsNativeGateway`, pas deviné. Trois entrées se sont révélées
  cross-platform (087 ouverture/fermeture, 092 inspection/arrêt processus
  via `System.Diagnostics.Process`, 085 redaction via calcul pur sur
  pixels déjà en mémoire) ; les 13 autres restent Windows-only.
- Modèle générique (`PlatformSupportMatrixReport`,
  `src/Auren.Contracts/Platform/`) : même convention que
  `ContextBudgetBuilder` — `SchemaVersion`, déterministe (testé).
- `Auren.AcceptanceRunner` écrit `platform-support-matrix.json` à chaque
  run, à côté d'`acceptance-report.json`.

**Vérifié par exécution réelle dans l'environnement de développement** : `Auren.Windows.Tests`
40/40 → **44/44** (4 nouveaux tests). Suite complète toujours 9/10 (même
échec pré-existant `Auren.Contracts.Tests`). `platform-support-matrix.json`
généré : `3/16 entries supported` sur ce Linux — exactement les trois
entrées cross-platform attendues.

**Confirmé sur une vraie machine le 2026-10-19** : `16/16 entries supported` sur sa
vraie machine Windows (`Microsoft Windows 10.0.26300`).

### 5 bugs de portabilité réels trouvés en confirmant 325/322 sur Windows (2026-10-19)

Tous dans les harnais de test (jamais dans le code produit), tous
invisibles dans l'environnement de développement Linux, tous revérifiés verts ici après
correction avant d'être reconfirmés sur une vraie machine :

1. **`Auren.Core.Tests`** : son propre helper `ChildExe()` (dupliqué de
   celui de `src/Auren.Core/Program.cs`, jamais synchronisé) ne rajoutait
   pas `.exe` sur Windows — `Process.Start` échouait avec "le fichier
   spécifié n'est pas une application valide". Fix : même suffixe
   conditionnel que l'original.
2. **`Auren.Windows.Tests`** (3 échecs) : `/bin/sleep` en dur pour ouvrir/
   terminer/fermer un process de test (087/092) — inexistant sur Windows.
   Fix : `SleepCommand()` choisit `/bin/sleep` sur Linux, `PING.EXE -n
   <N+1> 127.0.0.1` (vrai binaire System32, pas un alias cmd) sur
   Windows.
3. **`Auren.Memory.Tests`** : `TestObservabilityAndEncryptionAtRest` lisait
   `memory.db` en brut via `File.ReadAllText` pendant que la connexion
   SQLite du test le tenait encore ouvert — verrouillage obligatoire sur
   Windows (`IOException: being used by another process`), jamais vu sur
   Linux (verrous consultatifs). Fix : `db.Dispose()` avant la lecture
   brute.
4. **`Auren.DevTools.Tests`** : même famille que le bug 2,
   `TestDevCommandRunnerHandlesRealTimeout` lançait `"sleep"` en dur.
   Même fix `PING.EXE`/`sleep`.
5. **`Auren.Onboarding.Tests`** : `StartServer` redirigeait stdout/stderr
   du process serveur Kestrel sans jamais les lire — exactement la même
   classe de deadlock de pipe déjà trouvée et corrigée pour l'interop
   PowerShell (OCR/Hello, voir plus bas) : le tampon OS (bien plus petit
   sur Windows que sur Linux) se remplit après quelques logs de requête,
   le serveur bloque en écrivant une ligne de log en plein milieu d'une
   requête, jamais de réponse, timeout HttpClient à 100s. Fix : ne plus
   rediriger ces flux (rien ne les lisait de toute façon).

Revérifiés 9/9 suites vertes (hors `Contracts.Tests`, pré-existant) sur une vraie machine le 2026-10-19 après correction.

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
être faite depuis l'environnement de développement (pas de navigateur réel ici).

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
possible ici (hors de portée de l'environnement de développement, voir plus haut).

## Voix/audio — 034-051 (2026-10-19, moteurs réels dans `Auren.Audio`)

Décision prise le 2026-10-16 (`docs/setup-manual.md`, section 2) :
whisper.cpp (STT) + Piper (TTS), local/offline, aucun appel réseau à
l'exécution — implémentée et confirmée par exécution réelle le
2026-10-19.

```
vendor/whisper.cpp/, vendor/piper/, vendor/piper-voices/   binaires + modèles, jamais committés (.gitignore)
src/Auren.Audio/VendorPaths.cs                              résolution des chemins (env var, sinon défaut relatif au dépôt)
src/Auren.Audio/WhisperSttEngine.cs                         wrapper whisper-cli
src/Auren.Audio/PiperTtsEngine.cs                            wrapper piper
src/Auren.Audio/Program.cs                                   actions "transcribe"/"synthesize" du process enfant Audio
tests/Auren.Audio.Tests/                                     10e suite, 6/6 tests réels
```

**Binaires compilés/téléchargés pour de vrai dans l'environnement de développement** :
whisper.cpp cloné et compilé via cmake (cmake lui-même installé via pip
dans un venv, absent du système) — modèle `ggml-base.bin` (147 Mo,
Hugging Face). Piper : binaire Linux x86_64 prébuilt (release GitHub) +
voix française `fr_FR-siwis-medium` (Hugging Face, 63 Mo). Les deux
produisent un vrai fichier `.wav` lisible et une vraie transcription —
vérifié en ligne de commande avant d'écrire une ligne de C#, puis par la
suite de tests, puis par le programme réel.

**Même leçon anti-deadlock que l'interop PowerShell (083-085, voir plus
haut)** appliquée préventivement ici : les deux moteurs démarrent la
lecture de stdout/stderr *avant* `WaitForExit`, jamais après — jamais
mordus par ce bug précis cette fois, corrigé avant d'exister.

**Câblage identique à `system_ping` (067)**, pas un chemin parallèle :
deux `ToolDefinition` (`stt_transcribe`, `tts_synthesize`) ciblant
`ProcessRole.Audio`, dispatchées par `ToolCaller` → vérification du
droit d'invoquer le caller (`tool:stt_transcribe`/`tool:tts_synthesize`)
→ IPC réelle vers le process enfant `Auren.Audio` → vérification du
droit du process cible (`process:Audio`) → exécution. Dégradation
honnête `stt_not_configured`/`tts_not_configured` si binaire/modèle
absent (ex. machine Windows réelle avant qu'il installe `vendor/`) —
jamais une exception.

**Vérifié par exécution réelle dans l'environnement de développement** : `dotnet build
Auren.sln` 0 warning/0 erreur. `Auren.Audio.Tests` (nouveau, 6/6) :
synthèse réelle (vrai WAV RIFF/WAVE non vide), refus texte vide, refus
binaire absent, aller-retour réel texte→parole→texte (whisper.cpp
transcrit bien "Bonjour" dans l'audio généré par Piper — le reste de la
phrase varie selon les runs, une voix synthétique lisant un nom de
marque inhabituel n'est pas toujours transcrite à l'identique, pas un
bug), refus fichier audio absent, refus modèle absent. Programme réel
(`dotnet run --project src/Auren.Core`) : `Voice demo -> synthesize:
success=True ... transcribe: success=True result={"text":"Bonjour, je
suis Orène."}` — un aller-retour complet à travers toute la pile IPC/
Policy Engine, pas un appel direct aux moteurs. Suite d'acceptance
complète : **10/11** (nouvelle 10e suite verte, même échec pré-existant
`Auren.Contracts.Tests`, rien de cassé ailleurs).

**Hors de portée ici, à confirmer sur une vraie machine** : capture micro et lecture
haut-parleur en direct (pas de matériel dans l'environnement de développement) ; whisper.cpp
compilé et Piper téléchargé sous Windows (binaires Linux inutilisables
là-bas, `vendor/` jamais committé par design).

## À faire côté utilisateur
- **325/322 (Platform Support Matrix)** : confirmé en conditions 100%
  réelles le 2026-10-19 (`16/16 entries supported`). Rien à refaire.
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
- **Voix/audio (034-051)** : moteurs STT (whisper.cpp) et TTS (Piper)
  faits, câblés, confirmés en exécution réelle dans l'environnement de développement (voir
  section dédiée). Reste côté utilisateur : compiler whisper.cpp + télécharger
  Piper sous Windows (`vendor/`, jamais committé — voir
  `docs/setup-manual.md`, section 2) pour confirmer la même chose
  chez lui, puis la capture micro / lecture haut-parleur en direct,
  impossibles à tester ici faute de matériel.
- **Windows natif (086-092)** : fait, confirmé en conditions 100%
  réelles le 2026-10-16 (voir section dédiée plus haut). Rien à refaire.
  `Lock`/`Sleep`/`Restart`/`Shutdown`, `MoveApplicationWindow`/
  `SetMasterVolume`/`SetMasterMute`/`SetPowerProfile` restent non
  démontrés automatiquement (effets de bord réels) ; à tester
  manuellement s'il le souhaite un jour.
- **Windows natif (093-096)** : 095/096 confirmés en conditions 100%
  réelles le 2026-10-16 (`real desktop state`/`real session list`
  passent à `success=True`). `RunElevated` (093, vrai prompt UAC) et
  `RequestSensitiveActionVerification` (094, vraie demande Windows
  Hello) ne sont pas démontrés automatiquement ; à tester manuellement
  s'il le souhaite, sinon rien à refaire.
- **Windows natif (083-085)** : confirmé en conditions 100% réelles le
  2026-10-16 (voir section dédiée plus haut) — capture plein écran,
  capture fenêtre active, OCR et arbre d'accessibilité tous
  `success=True` sur sa vraie machine via `$env:AUREN_VISION_DEMO = "1"`.
  Rien à refaire. Toujours jamais démontré par défaut (sans la variable
  d'environnement) pour éviter de dumper le bureau réel de l'utilisateur à
  chaque run.
- **Windows natif (089, volume par application)** : confirmé en
  conditions 100% réelles le 2026-10-16 (voir section dédiée plus haut) —
  `real per-app audio sessions: success=True count=4`. Rien à refaire.
  Régler le volume/mute d'une application précise n'est pas démontré
  automatiquement (effet de bord réel), à tester manuellement s'il le
  souhaite.
- **Build sur machine Windows neuve** : si `dotnet build Auren.sln`
  échoue avec `Une stratégie de contrôle d'application a bloqué ce
  fichier`, c'est Smart App Control (sécurité Windows, pas un bug du
  projet) — désactivable dans `Paramètres` → `Confidentialité et
  sécurité` → `Sécurité Windows` → `Contrôle des applications et du
  navigateur`.

## UI / design (2026-10-19)

Habillage de `Auren.Onboarding` refait sur la palette « Terre cuite »
(clair + sombre), comportement inchangé — voir `UI-CONVENTIONS.md` pour
les règles et la table de variables. Nouveau `wwwroot/tokens.css`,
`style.css` réécrit pour n'utiliser que ces variables. **Rendu visuel à
valider par l'utilisateur** (voir message de livraison pour quoi tester en clair
et en sombre).
