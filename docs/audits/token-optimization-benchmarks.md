# Benchmarks d'optimisation des tokens — AUREN

Compagnon de `token-optimization-audit.md`.

## Mise à jour (Passe 5) : première vraie économie de tokens, mesurée avant/après

Scénario : le programme réel (`dotnet run --project src/Auren.Core`),
section "démo pipeline de contexte" — 5 blocs mémoire trouvés, dont
plusieurs dépassent le seuil `SummarizeAboveTokens` par bloc mais dont le
total tient largement dans le budget de 3000 tokens. Mesuré en isolant
`ContextBuilder.cs` seul via `git stash` (tout le reste du correctif et
les nouveaux tests restaient en place), même exécution sinon identique :

| Mesure | Avant (code d'origine) | Après (ce correctif) |
|---|---|---|
| Appels réels au résumeur (section pipeline) | 5 | **0** |
| Événements enregistrés par le routeur (programme entier) | 12 | **7** |
| Tokens du plan final (section pipeline) | 237 | 156 |

C'est une mesure réelle (compteur d'appels réel, pas déduit), pas une
estimation. Le fournisseur utilisé dans ce bac à sable est
`LocalStubProvider` (pas de clé API) — sa réponse canée est plus longue
que le contenu court qu'elle remplaçait, ce qui explique que le total de
tokens baisse (237→156) : avec un vrai résumeur, cette ligne irait dans
l'autre sens (un vrai résumé est plus court que l'original), mais le
nombre d'appels évités (5→0) ne dépend pas du fournisseur — c'est
l'économie que ce correctif démontre, pas la taille du texte produit par
le stub.

## Mise à jour (Passe 4) : coûts fiabilisés, un retry inutile mesuré et supprimé

- **TokenCostCalculator** : 7 tests purs couvrent entrée+sortie connues,
  lecture cache, création cache, tarif absent (→ `Unknown`, buckets
  nommés), tarif partiel (→ `PartiallyKnown`), zéro tokens avec tarif
  (→ `Known`-zéro, distinct d'`Unknown`-zéro), et absence de double
  comptage entre buckets à tarifs différents. Tous `[PASS]`, exécutés
  réellement.
- **B-10 (retry inutile)** : mesuré sur le même programme réel,
  avant/après, `git stash` isolé sur `ResilientExecutor.cs` seul —
  **avant** : `Attempt 1/2`... `Attempt 2/2`... `failed:
  provider_not_configured` pour chaque fournisseur cloud non configuré
  (`cloud-premium`, `cloud-fast`), avec un backoff entre les deux.
  **Après** : une seule tentative, rejet explicite et loggé
  ("non-retryable result... not retrying, not counted against the
  circuit breaker"). Zéro token concerné dans les deux cas (aucun appel
  HTTP n'est fait pour cette erreur précise) — gain de temps/cycles
  uniquement, présenté comme tel.
- **Régression détectée et réparée pendant cette passe** : le changement
  ci-dessus a fait échouer 2 tests existants qui vérifiaient que le
  disjoncteur comptabilisait cette erreur comme un échec — comportement
  devenu délibérément faux (même traitement que `policy_denied`). Les
  deux tests ont été corrigés pour vérifier le nouveau comportement
  correct, pas neutralisés : revérifiés `[PASS]` après correction.
- **Incident d'environnement, sans rapport avec AUREN** : les builds/runs
  répétés de cette session ont fini par accumuler des dizaines de
  processus serveur MSBuild/VBCSCompiler (réutilisation de nœud du SDK
  .NET) jusqu'à épuiser la RAM du bac à sable et faire échouer un build
  (`Cannot allocate memory`). Résolu en tuant les processus accumulés et
  en désactivant la réutilisation de nœud pour le reste de la session.
  Documenté dans l'audit (C-1) pour la traçabilité — ce n'est pas un
  gaspillage de ressources par AUREN.

## Mise à jour 2026-10-13 : build et tests exécutés réellement

La session d'audit initiale n'avait pas de SDK .NET. Pour la session de
suivi (priorité 1 : validation), un SDK .NET 8.0.130 — la version exacte
pinnée par `global.json`, pas une version plus récente qui aurait pu
masquer un problème de résolution — a été installé **avec l'accord
explicite de l'utilisateur**, via le script officiel Microsoft
`dotnet-install.sh`, en installation utilisateur (`~/.dotnet`, pas de
root, pas de modification système globale, réversible en supprimant ce
dossier).

Résultats réels, pas des estimations :

| Vérification | Commande | Résultat réel |
|---|---|---|
| Build complet | `dotnet build Auren.sln --nologo -v quiet` | Build succeeded. 0 Warning(s), 0 Error(s). |
| Tests `Auren.Contracts.Tests` | `dotnet run --project tests/Auren.Contracts.Tests` | 98/98 `[PASS]`, 0 `[FAIL]`, exit code 0 |
| Tests `Auren.Core.Tests` | `dotnet run --project tests/Auren.Core.Tests` | 14/14 `[PASS]`, 0 `[FAIL]`, exit code 0 |
| Tests `Auren.DevTools.Tests` | idem | 13/13 `[PASS]`, 0 `[FAIL]` |
| Tests `Auren.Files.Tests` | idem | 19/19 `[PASS]`, 0 `[FAIL]` |
| Tests `Auren.Memory.Tests` | idem | 27/27 `[PASS]`, 0 `[FAIL]` |
| Tests `Auren.Onboarding.Tests` | idem | 5/5 `[PASS]`, 0 `[FAIL]` |
| Tests `Auren.Secrets.Tests` | idem | 8/8 `[PASS]`, 0 `[FAIL]` |
| **Total** | | **184/184 verts, 0 échec** |

Inclus dans ces 184 : les 3 tests de la session d'audit initiale
(`TestFileToolCapsLargeReadDeterministically`,
`TestAnthropicProviderParsesCacheTokens`,
`TestTokenAnalyticsTracksRealCacheTokens`) et les 4 tests de la session de
suivi (`TestSummarizerSplitsStableInstructionForCaching`,
`TestSummarizerInstructionReachesOllamaAndLocalStubWhenSplit`,
`TestModelRouterPropagatesRealTokenCountsFromProvider`,
`TestModelRouterRecordsRealUsageWhenCollectorWired`) — tous `[PASS]`.

**Un bug pré-existant et sans rapport a été découvert en cours de route** :
`TestOllamaProviderReportsUnreachableClearly` plantait le process entier
(`Unhandled exception. System.Threading.Tasks.TaskCanceledException`)
avant que les tests suivants puissent s'exécuter. Vérifié avec `git
stash` que ce plantage est **identique sur le commit de départ**, donc
non introduit par cette session — propre au comportement réseau de ce bac
à sable (une connexion vers un port loopback fermé y expire par
annulation côté client au lieu d'être refusée immédiatement, ce qui
contourne le garde `when (!ct.IsCancellationRequested)` du provider).
Pour obtenir les 98/98 ci-dessus, ce test précis a été **temporairement**
commenté à chaque exécution intermédiaire de cette session de suivi, la
suite exécutée, puis le fichier restauré exactement à l'identique
(vérifié par `git diff` à chaque fois) avant de continuer — aucune trace
de cette manipulation ne reste dans le dépôt. Documenté dans `STATUS.md`,
non corrigé (hors périmètre de cette mission).

## Mise à jour (session de suivi) : B-7 — le vrai chemin d'exécution ne faisait pas remonter les tokens

L'étape 1 de cette mission ("n'affirme pas qu'un composant consomme des
tokens en production sans démontrer qu'il est effectivement appelé") a
mené à tracer le chemin réel d'une requête à travers `ModelRouter`, le
seul point d'entrée qu'un appelant légitime utilise réellement — la
lecture de `RouteAsync` montrait qu'il reconstruisait son `ModelResponse`
de retour à partir de trois champs seulement (`Success`, `Output`,
`ProviderUsed`), sans jamais recopier `InputTokens`/`OutputTokens`/les
compteurs de cache de la vraie réponse du fournisseur.

Vérifié empiriquement, pas seulement déduit de la lecture : `git stash
push -- src/.../ModelRouter.cs` pour isoler uniquement ce fichier à son
état d'avant correctif (tout le reste de cette session, y compris les
nouveaux tests, restait en place), puis `dotnet build`. Résultat réel :
**`error CS1739: The best overload for 'ModelRouter' does not have a
parameter named 'tokenAnalytics'`** — la solution ne compile plus du tout
sans le correctif, preuve que les deux nouveaux tests de routeur
dépendent réellement de ce changement et ne le valident pas par
coïncidence. `git stash pop` a restauré le correctif ; `dotnet build` et
la suite complète repassent ensuite à 98/98 puis 184/184 verts (voir
tableau ci-dessus). Détail complet dans `token-optimization-audit.md`,
finding B-7.

Ce correctif n'économise aucun token par lui-même (c'est de
l'instrumentation) mais est le prérequis strict de l'étape 4 de cette
mission : sans lui, brancher une vraie clé API n'aurait rien mesuré du
tout, les chiffres n'atteignant jamais le `TokenAnalyticsCollector`.

## Ce qui n'a toujours pas pu être benchmarké, et pourquoi

| Demandé par la mission | Pourquoi toujours non mesurable ici |
|---|---|
| Tokens d'entrée/sortie par requête réelle, coût réel, latence p50/p95 | Toujours aucun appel modèle réel possible (pas de clé `ANTHROPIC_API_KEY`, Ollama non vérifié avec un modèle chargé). |
| Taux de cache (lu depuis le cache de prompt) | Nécessite un appel réel ; l'instrumentation pour le mesurer a été ajoutée (B-5) et est elle-même vérifiée par test, mais n'a encore rien de réel à agréger. |
| Avant/après sur un corpus de tâches AUREN (conversation simple, mission multi-agent, etc.) | Ce corpus suppose une boucle de conversation multi-tours en production, qui n'existe pas encore dans ce dépôt (voir audit, constat général). |

Ces limites restantes sont liées à l'absence de clé API et à l'état
d'avancement du projet (pas encore de boucle multi-tours), pas à
l'environnement d'exécution — celui-ci peut désormais compiler et tester
réellement le code.

## Mesures déterministes faites dans cette session

### 1. Taille du contexte "dev-time" par défaut avant/après `CLAUDE.md`

| | Avant | Après |
|---|---|---|
| Fichier d'instructions à la racine | aucun | `CLAUDE.md`, ~4,3 Ko |
| Point d'entrée documenté pour "où en est le projet" | aucun pointeur explicite — `README.md` (132 736 octets) était la seule piste évidente | `STATUS.md` (1 747 octets), cité en premier dans `CLAUDE.md` |

Lecture : dans le pire cas plausible (une session lit `README.md` en
entier faute de mieux), le pointeur vers `STATUS.md` réduit la lecture
d'entrée d'ordre de grandeur ~132 Ko → ~1,7 Ko pour la même question "où
en est le projet". C'est une réduction de structure, pas une mesure de
tokens réellement consommés par une session passée (non instrumentée).

### 2. Effet de la troncature déterministe de `read_file` (B-1)

Calcul déterministe, pas une exécution :

- Avant : `read_file` sur un fichier de taille `N` caractères retournait
  `N` caractères, sans plafond.
- Après : retourne `min(N, 40000)` caractères + ~110 caractères de marqueur
  si tronqué.
- Pour un fichier de 500 000 caractères (exemple arbitraire, pas une
  mesure réelle d'un fichier du dépôt) : 500 000 → 40 110 caractères
  retournés, soit **~92 % de réduction** de ce qui est retourné par cet
  appel d'outil précis. À l'estimateur du projet (4 caractères/token,
  `TokenEstimator`), 125 000 tokens → ~10 027 tokens pour ce seul appel.
- Confiance : élevée sur l'arithmétique (déterministe par construction) —
  **et désormais vérifiée par exécution réelle** : le test
  `TestFileToolCapsLargeReadDeterministically` (`tests/Auren.Core.Tests`)
  a été exécuté (`dotnet run`) et est `[PASS]`, avec un fichier réellement
  écrit sur disque, réellement lu, et le marqueur de troncature réellement
  vérifié dans la chaîne retournée — pas seulement l'arithmétique seule.

### 3. Croissance de `README.md`

- 69 capacités livrées → 132 736 octets (`STATUS.md`, `wc -c`).
- ≈ 1 924 octets par capacité en moyenne (mesure arithmétique directe sur
  l'état actuel, pas une projection garantie — le contenu par capacité
  n'est pas uniforme).
- Extrapolation **non garantie** (le rythme peut changer) à titre
  indicatif seulement : à ce rythme moyen, 326 capacités donneraient environ
  627 000 octets, soit ~4,7× la taille actuelle. C'est l'argument
  derrière la recommandation A-2 (découpage par domaine), pas une
  prédiction ferme.

## Protocole pour la prochaine session avec une clé API disponible

Le SDK .NET n'est plus le facteur bloquant (voir la mise à jour en tête de
ce document). Pour transformer ce qui reste de ce document en vraie
comparaison avant/après avec des chiffres d'exécution modèle réel :

1. Avec `ANTHROPIC_API_KEY` défini : exécuter un appel avec et sans
   `StableSystemPrompt` renseigné sur la même requête répétée 2-3 fois, et
   lire `ModelResponse.CacheReadInputTokens` (maintenant exposé, B-5) pour
   obtenir un vrai taux de cache plutôt qu'une estimation.
2. Construire le petit corpus de tâches recommandé par la mission
   (conversation simple, recherche mémoire, gros historique, mission
   multi-agent) seulement une fois qu'une vraie boucle multi-tours existe
   dans `src/Auren.Core` — avant cela, le corpus n'aurait rien de réel à
   exécuter.
