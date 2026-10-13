# Audit d'optimisation des tokens — AUREN

Date : 2026-10-13 (mis à jour le même jour après installation d'un SDK
.NET et exécution réelle des tests, voir "Mise à jour" en fin de section
méthode). Portée : dépôt `Auren` (C#/.NET 8, solution `Auren.sln`), état au
commit `c268092`. Référencé depuis `CLAUDE.md`.

## Méthode et limites de cet audit

- Lecture ciblée (grep par symbole, lecture de fichiers précis), pas de
  lecture intégrale du dépôt. `STATUS.md` et `README.md` donnent l'historique
  détaillé déjà écrit par les sessions précédentes ; cet audit ne le
  recopie pas.
- **Mise à jour (même jour)** : un SDK .NET 8.0.130 (version exacte pinnée
  par `global.json`) a depuis été installé dans ce bac à sable via le
  script officiel `dotnet-install.sh` (installation utilisateur, sans
  root — `~/.dotnet`), avec l'accord explicite de l'utilisateur. `dotnet
  build Auren.sln` passe avec 0 warning / 0 erreur. Les 7 projets de test
  du dépôt (`dotnet run --project tests/<Nom>`, le harnais maison décrit
  dans `CLAUDE.md`) ont été exécutés réellement : **180/180 verts, 0
  échec**, incluant les 3 nouveaux tests de cette session. Le détail par
  finding ci-dessous est mis à jour en conséquence. Un bug pré-existant et
  sans rapport avec cet audit a aussi été découvert à cette occasion
  (`OllamaProvider` plante sur un cas de cancellation propre à ce bac à
  sable) — confirmé pré-existant via `git stash` sur le commit de départ,
  documenté dans `STATUS.md`, non corrigé ici (hors périmètre de cette
  mission).
- **Aucune clé `ANTHROPIC_API_KEY` n'est disponible** et Ollama n'a pas été
  vérifié comme ayant un modèle chargé. Aucun appel LLM réel n'a donc pu
  être effectué pour mesurer un coût, une latence ou un taux de cache en
  conditions réelles. Les chiffres de ce document qui portent sur des
  appels modèle sont soit des comptages déterministes sur le code existant
  (ex. taille de fichiers), soit explicitement marqués "non mesuré".
- Le projet est à ~69/326 capacités (`STATUS.md`) et n'a pas encore de
  boucle de conversation multi-tours en production — `src/Auren.Core/Program.cs`
  est un script de démonstration/intégration, pas une application servant
  de vraies conversations. Plusieurs des catégories de gaspillage visées
  par la mission (historique conversationnel envoyé en entier, boucles
  d'agents en mission longue, etc.) n'ont donc **pas encore de instance
  réelle à mesurer** — elles sont listées comme risques architecturaux à
  surveiller quand cette boucle existera, pas comme bugs constatés
  aujourd'hui.

## Vue d'ensemble : ce qui est déjà bien conçu

Avant la liste des problèmes, ce qui existe déjà et répond correctement à
une partie de la mission (pour éviter de le "re-découvrir" ou le refaire) :

- `ContextBudgetBuilder` (`src/Auren.Contracts/Context/ContextBudgetBuilder.cs`) :
  budget par catégorie (système/mémoire/historique/outils/réserve de
  sortie), réserve de sortie prélevée en premier, troncature déterministe
  documentée, et **déterministe/reproductible** (testé : rejouer la même
  requête donne le même plan).
- `ContextBuilder.BuildProgressivelyAsync` (`src/Auren.Core/ContextBuilder.cs`) :
  retrieval progressif réel (largeurs 3 → 10 → 25, élargit seulement si le
  budget n'est pas à 70 % ou que les résultats ne progressent plus).
- `ContextRelevanceScorer` + `ContextDeduplicator` : scoring multi-facteurs
  et déduplication réellement branchés dans `ContextBuilder`, pas seulement
  écrits et oubliés.
- `HierarchicalSummarizer` : compression récursive réelle, retombe sur le
  contenu original (jamais une perte silencieuse) si l'appel modèle échoue.
- `TokenAnalyticsCollector` : agrégation progressive à mémoire bornée,
  distingue mesures exactes vs estimées, trace le coût évité par le
  routage.
- `ModelRouter` : classement coût/qualité/latence avec tie-break
  intelligent (confirmé par le commit récent `98ad59a`), zero-cloud mode
  structurel via `EmergencyFreeze`, filtrage de confidentialité
  structurel (pas une vérification a posteriori).
- `StructuredLogger.Redact` : redaction de secrets déjà appliquée aux logs
  et à l'`AuditLog`, pas seulement promise en commentaire.
- Prompt caching Anthropic (`cache_control: ephemeral`) déjà codé
  correctement dans `AnthropicCloudProvider` — voir finding B-5/B-6 pour ce
  qui manque encore autour de cette pièce.

## Constat général sur les deux catégories "Claude Code" vs "moteur AUREN"

Ce dépôt les confond rarement dans le code — il n'y en a d'ailleurs presque
aucune trace de "Claude Code" lui-même dans le code applicatif, à raison :
ce ne sont pas le même système. Les findings ci-dessous sont classés A
(temps de développement avec Claude Code sur ce dépôt), B (moteur AUREN en
fonctionnement) ou C (ressources).

---

## A-1 — Aucune instruction Claude Code n'existait pour ce dépôt

- **Catégorie** : A (dev-time Claude Code).
- **Fichiers** : racine du dépôt (absence de `CLAUDE.md`).
- **Cause démontrée** : `find . -iname "CLAUDE.md"` ne retournait rien avant
  cet audit. Sans ce fichier, chaque session Claude Code devait
  redécouvrir la structure du dépôt (quel fichier lire en premier,
  `STATUS.md` vs `README.md` de 132 Ko) à partir de zéro, ou risquait de
  lire `README.md` en entier faute d'un pointeur plus court.
- **Consommation actuelle** : non mesurable rétroactivement (dépend des
  sessions passées, non instrumentées) — cause plausible et bien identifiée
  plutôt que mesurée.
- **Optimisation faite** : création de `CLAUDE.md` (racine), court, qui
  pointe vers `STATUS.md` en premier, explique les contraintes réelles du
  bac à sable (pas de SDK .NET, pas de NuGet), et rappelle les invariants
  de sécurité à préserver.
- **Gain attendu** : élevé, confiance moyenne (pas de mesure avant/après
  possible sans deux sessions comparables — mais le mécanisme lui-même,
  "donner un point d'entrée court au lieu de forcer une redécouverte", est
  un principe bien établi, pas une hypothèse risquée).
- **Risque** : nul (fichier additif, n'affecte aucun comportement runtime).
- **Coût d'implémentation** : fait.
- **Validation** : observer, dans les prochaines sessions, si `README.md`
  est encore lu en entier malgré ce fichier.

## A-2 — `README.md` est un journal append-only non borné (132 Ko)

- **Catégorie** : A (dev-time) avec un risque croissant.
- **Fichiers** : `README.md`.
- **Cause démontrée** : chaque capacité livrée ajoute une section
  `## Mise à jour : ...` à la fin, jamais archivée. `wc -c README.md` = 132 736
  octets aujourd'hui pour 69 capacités sur 326 visées — une extrapolation
  linéaire (non une mesure) donnerait un fichier plusieurs fois plus gros
  une fois le projet complet.
- **Optimisation proposée (non faite)** : `STATUS.md` existe déjà comme
  résumé court et à jour — c'est la bonne mécanique. Ce qui manque est un
  découpage de `README.md` par domaine/cluster de capacités (ex. un fichier
  par domaine : Fondations, Mémoire, Context Engineering, Fichiers, Dev
  Tools...) avec un index court en tête, pour qu'une tâche sur un domaine
  précis n'ait besoin de charger que la section concernée. **Non fait ici**
  parce que découper un historique de 8000+ lignes sans perdre ou mal
  classer de contenu est un travail qui demande une vérification humaine
  du résultat (quelle section va où), pas seulement une édition mécanique
  — risque de corruption de l'historique si fait à l'aveugle.
- **Gain attendu** : moyen à élevé à long terme, confiance moyenne.
- **Risque** : faible si fait avec soin (perte d'historique si mal fait).
- **Coût d'implémentation** : moyen (ce n'est pas fait dans cette session —
  décision à prendre : le faire maintenant avec vérification, ou continuer
  à accepter la croissance du fichier tant que `STATUS.md` reste le point
  d'entrée réel).
- **Validation** : comparer la taille totale lue par une session type avant
  / après, une fois fait.

## B-1 — `read_file` retournait le contenu entier d'un fichier sans limite

- **Catégorie** : B (moteur AUREN).
- **Fichiers** : `src/Auren.Core/FileTools.cs` (outil `read_file`).
- **Cause démontrée** : avant modification, `ResultJson` encapsulait
  `Encoding.UTF8.GetString(result.Content!)` sans aucune borne de taille —
  un fichier de plusieurs Mo serait retourné intégralement, qu'il finisse
  dans un log, un `AuditLog`, ou (une fois la boucle multi-tours construite)
  dans un prompt.
- **Optimisation faite** : troncature déterministe à `DefaultMaxReadChars`
  = 40 000 caractères (~10 000 tokens à l'estimateur du projet), avec un
  marqueur explicite indiquant la troncature, la taille réelle, et que le
  fichier sur disque est intact. Paramètre configurable
  (`maxReadChars`) plutôt qu'une constante figée.
  **Pourquoi une troncature déterministe et pas `ToolResultCompressor`
  (LLM)** : résumer un fichier via un modèle coûte un appel complet dont
  l'entrée est... le fichier entier — ça coûterait plus de tokens que ça
  n'en économise pour une lecture ponctuelle. La mission elle-même
  recommande la pagination/troncature déterministe pour les gros documents
  (section 5.5) plutôt qu'un appel modèle pour une opération simple
  (section 5.6).
- **Gain attendu** : élevé pour le cas d'usage (fichiers volumineux),
  confiance élevée (déterministe, testé par construction) — mais fréquence
  réelle non mesurable (pas encore de vraie utilisation en production).
- **Risque fonctionnel** : faible. Un appelant qui avait besoin du contenu
  complet d'un fichier de plus de 40 000 caractères ne le reçoit plus
  intégralement en un seul appel — **aucune capacité de lecture partielle
  par offset n'existe aujourd'hui** pour compenser ; c'est noté
  explicitement comme limite plutôt que caché.
- **Coût d'implémentation** : fait (patch ciblé, ~15 lignes).
- **Validation** : nouveau test
  `TestFileToolCapsLargeReadDeterministically` dans
  `tests/Auren.Core.Tests/Program.cs` — **exécuté réellement**
  (`dotnet run --project tests/Auren.Core.Tests`) : PASS, ainsi que les 13
  autres tests de ce projet (14/14 verts, 0 échec).

## B-2 — `ContextTierClassifier` est écrit mais n'est appelé par rien

- **Catégorie** : B (moteur AUREN) — capacité probablement livrée au sens
  "le code existe" mais pas câblée.
- **Fichiers** : `src/Auren.Contracts/Context/ContextTierClassifier.cs`
  (21 lignes).
- **Cause démontrée** : `grep -rl ContextTierClassifier src/` ne retourne
  que son propre fichier. Aucun appelant dans `ContextBuilder`,
  `AgentOrchestrator`, ou `Program.cs`. Confirmé par l'exécution réelle des
  tests : `tests/Auren.Contracts.Tests` contient déjà un test unitaire
  isolé ("context tier classifier: ...") qui passe — la classe fonctionne
  correctement, elle est seulement inatteignable depuis un vrai chemin
  d'exécution.
- **Optimisation proposée (non faite)** : soit le câbler dans le pipeline
  de mémoire (distinguer faits persistants / décisions / préférences /
  historique de session / hypothèses, comme demandé section 5.2 de la
  mission) une fois qu'un vrai point d'intégration existe, soit documenter
  explicitement dans `STATUS.md` qu'il attend son intégration. **Non câblé
  ici** : le forcer dans `ContextBuilder` sans savoir comment les classes
  de mémoire existantes (`EpisodicMemoryStore`, `ShortTermMemoryStore`,
  `UserPreferenceStore`) doivent lui fournir des entrées serait inventer un
  contrat d'intégration non spécifié, à l'opposé de "ne pas remplacer une
  capacité prévue par une version simplifiée".
- **Gain attendu** : inconnu tant que non câblé (actuellement nul : code
  mort ne consomme ni n'économise rien).
- **Risque** : nul à laisser tel quel ; risque moyen si câblé à la hâte
  sans tests de non-régression sur la mémoire.
- **Coût d'implémentation** : moyen, dépend de la conception de
  l'intégration — décision à prendre lors d'une prochaine session dédiée à
  la mémoire.
- **Validation** : une fois câblé, test vérifiant qu'un snippet marqué
  "décision" survit à un nettoyage qui purgerait une simple "hypothèse".

## B-3 — `ToolResultCompressor` est écrit mais n'est appelé par rien

- **Catégorie** : B (moteur AUREN).
- **Fichiers** : `src/Auren.Contracts/Context/ToolResultCompressor.cs`.
- **Cause démontrée** : `grep -rl ToolResultCompressor src/` ne retourne que
  son propre fichier. `AgentOrchestrator.RunTurnAsync` retourne
  `toolResult` (le `CommandResultPayload` brut) sans jamais passer par ce
  compresseur. Confirmé par l'exécution réelle des tests : le test unitaire
  isolé existant ("tool-result compressor: ...") passe — correct en
  isolation, juste jamais appelé par un vrai chemin d'exécution.
- **Nuance importante** : ce n'est pas un trou de sécurité ni une
  régression — `ContextBuilder` applique déjà, en interne, la même logique
  de principe (seuil `SummarizeAboveTokens` + `HierarchicalSummarizer`) aux
  blocs de mémoire/recherche. `ToolResultCompressor` est redondant avec ce
  chemin-là pour ce cas d'usage précis ; il reste utile pour un résultat
  d'outil brut qui entrerait directement dans un prompt **sans** repasser
  par `ContextBuilder` — chemin qui n'existe pas encore dans ce dépôt (pas
  de boucle multi-tours réelle).
- **Optimisation proposée (non faite)** : soit le supprimer comme
  doublon si `ContextBuilder` reste le seul point d'entrée des contenus
  volumineux vers un prompt, soit le brancher dans
  `AgentOrchestrator.RunTurnAsync` le jour où un résultat d'outil peut
  directement redevenir de l'historique de conversation. Décision
  délibérément laissée ouverte : la supprimer maintenant serait prématuré
  (elle documente une capacité du manuel), la câbler maintenant serait
  spéculatif (aucun appelant réel ne l'exige encore).
- **Gain attendu** : nul aujourd'hui (code mort), potentiellement élevé le
  jour où une vraie boucle de conversation existe.
- **Risque** : nul en l'état.
- **Coût d'implémentation** : non fait, décision différée.
- **Validation** : N/A tant que non câblé.

## B-4 — Le cache de prompt Anthropic était codé correctement mais n'était jamais réellement activé (partiellement résolu, voir B-6)

- **Catégorie** : B (moteur AUREN).
- **Fichiers** : `src/Auren.Contracts/ModelRouting/AnthropicCloudProvider.cs`
  (le mécanisme), `src/Auren.Core/ContextBuilder.cs` et
  `src/Auren.Core/DelegatingProvider.cs` (les appelants réels).
- **Cause démontrée (constat de la session d'audit initiale)** :
  `grep -rn StableSystemPrompt src/ tests/` montrait que ce champ n'était
  renseigné **que dans les tests unitaires** du provider. Aucun appelant
  réel (`ContextBuilder`, `HierarchicalSummarizer` via `DelegatingProvider`,
  `Program.cs`) ne le renseignait jamais. Le mécanisme de cache était donc
  prouvé correct au niveau unitaire, mais n'économisait rien en pratique.
- **Mise à jour (session suivante)** : un appelant réel existe maintenant
  — voir **B-6** ci-dessous. Le cas qui reste vrai et documenté, non
  construit (anticiperait une capacité non spécifiée) : un vrai
  `ContextBudgetPlan.Allocations[System]` passé comme `StableSystemPrompt`
  d'un tour de conversation complet à l'autre, ce qui suppose une boucle
  multi-tours qui n'existe toujours pas dans ce dépôt.
- **Gain attendu** : élevé une fois câblé en production (confiance élevée
  sur le principe, documenté par Anthropic) ; **non mesurable en
  conditions réelles ici** (pas de clé `ANTHROPIC_API_KEY`), mais B-6 en
  teste maintenant le comportement exact avec une réponse HTTP simulée
  fidèle au format réel de l'API.
- **Risque** : nul.
- **Coût d'implémentation** : partiellement fait (B-6) ; le reste différé
  à la construction de la boucle d'agent réelle.

## B-5 — Impossible de mesurer un taux de cache même si le cache était utilisé

- **Catégorie** : B (moteur AUREN) — instrumentation manquante.
- **Fichiers** : `src/Auren.Contracts/ModelRouting/ModelRoutingModels.cs`,
  `AnthropicCloudProvider.cs`, `src/Auren.Contracts/Context/TokenAnalyticsCollector.cs`.
- **Cause démontrée** : `ModelResponse` ne portait que `InputTokens` /
  `OutputTokens`. L'API Anthropic retourne pourtant aussi
  `cache_read_input_tokens` et `cache_creation_input_tokens` dans son objet
  `usage` — ces champs n'étaient ni parsés, ni stockés, ni agrégés. La
  mission exige explicitement : "Mesure les tokens lus depuis le cache... /
  N'annonce aucun gain de cache sans métriques réelles." Avant cette
  session, ce codebase **ne pouvait pas** produire cette mesure même s'il
  avait voulu le faire.
- **Optimisation faite** :
  1. `AnthropicUsage`/`ModelResponse` portent maintenant
     `CacheReadInputTokens`/`CacheCreationInputTokens` (nullable — `null`
     veut dire "non rapporté", pas "zéro").
  2. `TokenUsageEvent`/`TokenAnalyticsSummary` agrègent
     `TotalCacheReadTokens`/`TotalCacheCreationTokens`, en respectant le
     même principe de bornage mémoire progressif que le reste du
     collecteur.
- **Gain attendu** : ne réduit aucun token par lui-même — c'est de
  l'instrumentation, prérequis pour pouvoir un jour mesurer/valider le gain
  réel de B-4 au lieu de le supposer.
- **Risque** : très faible (champs additifs, aucun champ `required`
  modifié — aucun appelant existant n'est cassé).
- **Coût d'implémentation** : fait.
- **Validation** : nouveaux tests
  `TestAnthropicProviderParsesCacheTokens` et
  `TestTokenAnalyticsTracksRealCacheTokens`
  (`tests/Auren.Contracts.Tests/Program.cs`) — **exécutés réellement**
  (`dotnet run --project tests/Auren.Contracts.Tests`) : PASS, ainsi que
  les 92 autres tests de ce projet (94/94 verts, 0 échec).

## B-6 — `HierarchicalSummarizer` répétait une instruction fixe en entier à chaque appel, sans jamais pouvoir la mettre en cache

- **Catégorie** : B (moteur AUREN) — appel LLM évitable en partie (étape 2
  de la mission suivante : "les appels au modèle évitables").
- **Fichiers** : `src/Auren.Contracts/Context/HierarchicalSummarizer.cs`,
  `src/Auren.Contracts/ModelRouting/OllamaProvider.cs`,
  `src/Auren.Contracts/ModelRouting/LocalStubProvider.cs`.
- **Cause démontrée** : `SummarizeAsync` construisait un seul `Prompt`
  concatenant l'instruction fixe ("Summarize the following text in
  approximately {N} characters...") et le contenu variable, envoyés comme
  un seul bloc non séparable. Dans `ContextBuilder.BuildFromSearchResultAsync`,
  chaque bloc mémoire au-dessus du seuil `SummarizeAboveTokens` déclenche
  un appel `SummarizeAsync` **avec le même `targetTokens`** pour toute la
  requête — donc la même instruction, mot pour mot, répétée dans chaque
  appel, sans jamais pouvoir bénéficier du cache de prompt d'Anthropic
  puisqu'elle n'était jamais isolée dans un bloc système séparé.
- **Optimisation faite** : `SummarizeAsync` sépare maintenant l'instruction
  fixe (`StableSystemPrompt`) du contenu variable (`Prompt`). Pour
  `AnthropicCloudProvider`, cela active réellement `cache_control` sur
  l'instruction — des appels successifs partageant le même `targetTokens`
  (le cas réel dans `ContextBuilder` et dans
  `SummarizeHierarchicallyAsync`) peuvent désormais être servis depuis le
  cache côté Anthropic au lieu de rebillé comme tokens d'entrée neufs à
  chaque fois.
- **Risque identifié et corrigé avant qu'il ne morde** : `OllamaProvider`
  et `LocalStubProvider` ignoraient totalement `StableSystemPrompt` (ils
  ne lisaient que `Prompt`). Comme le routage par `Priority.Cost` — utilisé
  par `HierarchicalSummarizer` — préfère justement les fournisseurs
  locaux/gratuits, ce changement aurait **silencieusement supprimé
  l'instruction** pour la voie la plus probable en pratique, donnant au
  modèle local un contenu à résumer sans lui dire quoi en faire. Corrigé
  dans le même commit : les deux providers réassemblent maintenant
  `StableSystemPrompt + "\n\n" + Prompt`, soit **exactement** le texte
  combiné qu'ils recevaient avant cette session — aucun changement de
  comportement pour eux, juste une reconstruction en aval au lieu d'une
  concaténation en amont.
- **Gain attendu** : réel mais non quantifiable précisément ici (dépend du
  tarif de cache d'Anthropic et du nombre de blocs résumés par requête) —
  non nul dès qu'un `ContextBuilder` réel résume plus d'un bloc avec le
  même seuil, ce qui est le cas normal (`SummarizeAboveTokens` est fixe
  par requête). Confiance élevée sur le mécanisme (même mécanisme que
  B-5/B-7, déjà vérifié par test), non mesurable en coût réel sans clé API.
- **Risque fonctionnel** : nul — vérifié par test que le texte envoyé à
  Ollama/au stub local est inchangé caractère pour caractère.
- **Coût d'implémentation** : fait (3 fichiers, changements courts).
- **Validation** : nouveaux tests
  `TestSummarizerSplitsStableInstructionForCaching` (vérifie que
  l'instruction atterrit dans un bloc système marqué `cache_control` et
  que le message utilisateur ne contient que le contenu brut) et
  `TestSummarizerInstructionReachesOllamaAndLocalStubWhenSplit` (garde de
  non-régression : Ollama et le stub local reçoivent toujours
  l'instruction complète) — **exécutés réellement**, PASS.

## B-7 — Le routeur de modèles jetait les compteurs de tokens réels du fournisseur avant qu'un appelant puisse les voir

- **Catégorie** : B (moteur AUREN) — la découverte la plus significative
  de cette session de suivi.
- **Fichiers** : `src/Auren.Contracts/ModelRouting/ModelRouter.cs`.
- **Cause démontrée** : dans `RouteAsync`, l'appel réussi au fournisseur
  (`provider.CompleteAsync`) produisait un `ModelResponse` complet —
  `InputTokens`, `OutputTokens`, `CacheReadInputTokens`,
  `CacheCreationInputTokens` tous correctement remplis par
  `AnthropicCloudProvider` (vérifié B-5). Mais ce `ModelResponse` n'était
  converti qu'en `CommandResultPayload` (un contrat générique partagé avec
  tout le reste de l'IPC, sans champ pour des compteurs de tokens) avant
  de reconstruire, à la ligne de retour, un **nouveau**
  `ModelResponse { Success = true, Output = result.ResultJson, ProviderUsed = profile.Name }`
  — sans aucun des champs de tokens. Puisque `ModelRouter` est le **seul**
  chemin réel qu'un appelant légitime utilise pour parler à un modèle
  (l'accès direct à un provider contourne la politique de sécurité), **tout
  appelant réel perdait ces données**, y compris l'instrumentation de cache
  ajoutée en B-5 — qui était donc correcte et testée au niveau du provider,
  mais invisible au niveau du seul point d'entrée réel. Confirmé
  empiriquement : `git stash` isolé sur `ModelRouter.cs` seul (en gardant
  le reste du correctif et les nouveaux tests) fait échouer la compilation
  de la solution entière (`error CS1739: ... does not have a parameter
  named 'tokenAnalytics'`) — voir `token-optimization-benchmarks.md` pour
  le détail de cette vérification.
- **Optimisation faite** :
  1. La réponse réelle du fournisseur est désormais capturée (variable
     fermée sur la tentative, correcte même avec retry : elle contient
     toujours la tentative qui a effectivement produit le résultat
     retourné) et ses champs de tokens propagés dans le `ModelResponse`
     final.
  2. Un paramètre optionnel `TokenAnalyticsCollector? tokenAnalytics` a été
     ajouté au constructeur de `ModelRouter` (par défaut `null`, aucun
     changement pour tout appelant existant). Quand il est fourni, chaque
     complétion réussie enregistre un `TokenUsageEvent` réel : compteurs
     exacts du fournisseur si disponibles (sinon estimation déterministe,
     jamais mélangée avec de l'exact), coût réel (`profile.CostPerCall`),
     et **coût évité calculé à partir des fournisseurs réellement
     éligibles à cet appel précis** (le plus cher parmi eux moins celui
     réellement utilisé) — pas une figure de démonstration déconnectée du
     routage réel.
- **Pourquoi ce n'était pas câblé avant** : la seule utilisation
  précédente de `TokenAnalyticsCollector` était un événement de démo
  synthétique dans `Program.cs` (tokens estimés du pipeline de contexte,
  sans rapport avec un vrai appel modèle) — rien n'avait jamais relié le
  collecteur à un vrai appel routé.
- **Gain attendu** : c'est de l'instrumentation (aucune économie directe
  de tokens), mais c'est le prérequis exact de l'étape 4 de cette mission
  ("mesurer... coût calculé à partir des tarifs effectivement
  configurés") — sans ce correctif, un vrai benchmark avant/après avec une
  clé API aurait mesuré... rien, parce que les chiffres n'auraient jamais
  atteint le collecteur.
- **Risque fonctionnel** : très faible — paramètre additif, comportement
  par défaut inchangé (pas de collecteur = pas d'enregistrement), tous les
  appels existants au constructeur de `ModelRouter` restent valides tels
  quels (paramètre optionnel ajouté en dernière position).
- **Coût d'implémentation** : fait.
- **Validation** : deux nouveaux tests —
  `TestModelRouterPropagatesRealTokenCountsFromProvider` (le `ModelResponse`
  retourné par `RouteAsync` porte bien les compteurs réels de la réponse
  HTTP simulée) et `TestModelRouterRecordsRealUsageWhenCollectorWired`
  (un `TokenAnalyticsCollector` fourni enregistre bien un événement réel,
  `Estimated` quand le fournisseur utilisé n'en rapporte pas, avec le bon
  coût évité calculé depuis les fournisseurs réellement éligibles) — tous
  les tests `model router *` existants (6) restent verts également.

---

# Passe 3 — validation de bout en bout (2026-10-13, suite)

Trace complète du chemin réel : `ModelProvider → ModelRouter →
TokenAnalyticsCollector → consommateurs`, demandée explicitement pour
cette passe. Les findings B-7 (ci-dessus, passe précédente) avaient déjà
corrigé la propagation provider→router. Ce qui suit couvre le reste du
chemin (router→collecteur→consommateur réel) et la vérification du cache
Anthropic de bout en bout.

## B-8 — Le seul point d'intégration réel du dépôt ne branchait jamais son propre `TokenAnalyticsCollector` sur `ModelRouter`

- **Catégorie** : B (moteur AUREN) — "les appels où les métriques restent
  absentes" (demande explicite de cette passe).
- **Fichiers** : `src/Auren.Core/Program.cs`.
- **Cause démontrée** : `Program.cs` construit un `ModelRouter` à la
  ligne 156 (avant ce correctif) et un `TokenAnalyticsCollector` séparé,
  bien plus tard, à la ligne 885 — jamais passés l'un à l'autre. Résultat
  mesuré en exécutant réellement le programme
  (`dotnet run --project src/Auren.Core`, tué après le log pertinent,
  aucune invention) : le log "Token analytics demo" affichait
  **"1 event(s) recorded"** — uniquement l'événement de démo synthétique
  du pipeline de contexte, alors que le programme avait déjà effectué
  plus d'une dizaine d'appels réels via `modelRouter.RouteAsync` avant ce
  point (ping, orchestrateur d'agent, outils fichiers, etc.).
- **Optimisation faite** : `tokenAnalytics` est maintenant construit avant
  `modelRouter` et passé à son constructeur (`tokenAnalytics:
  tokenAnalytics`) ; la déclaration tardive a été supprimée (même
  variable réutilisée).
- **Gain mesuré (réel, pas estimé)** : même exécution du même programme,
  avant/après, rien d'autre changé : **1 événement → 12 événements**
  enregistrés au même point du log. Ce n'est pas une économie de tokens
  (c'est de la visibilité), mais c'est une mesure réelle d'un gap réel,
  obtenue par exécution du programme deux fois (`git stash` isolé sur ce
  seul fichier pour le "avant", `git stash pop` pour revenir au "après").
- **Risque** : nul — un seul site d'appel modifié, build et 184 tests
  revérifiés verts après le changement.
- **Coût d'implémentation** : fait.
- **Validation** : exécution réelle du programme (pas un test automatisé
  — `Program.cs` est un script de démo/intégration, pas couvert par le
  harnais de tests). Logs bruts conservés dans
  `/tmp/core_demo_before.log` / `/tmp/core_demo_run.log` de cette session
  (non committés, scratch local).

## B-9 — Le coût enregistré ne reflétait pas le tarif réel par token (corrigé en Passe 4)

- **Catégorie** : B (moteur AUREN) — "cohérence entre tokens
  facturables... et coût estimé" (demande explicite de cette passe).
- **Fichiers** : `src/Auren.Contracts/ModelRouting/ModelRouter.cs`
  (`RecordTokenUsage`), `ModelProviderProfile.CostPerCall`.
- **Cause démontrée** : `CostUsd` enregistré dans chaque
  `TokenUsageEvent` est `profile.CostPerCall` — un **chiffre fixe par
  appel**, déjà présent dans le code pour classer les fournisseurs
  (routage par coût), pas un calcul à partir des compteurs réels de
  tokens. Aucun tarif par type de token (entrée pleine tarif, lecture
  cache à tarif réduit, écriture cache à tarif majoré, sortie) n'est
  configuré nulle part dans ce dépôt. Conséquence directe : un appel qui
  bénéficie massivement du cache et un appel identique qui n'en bénéficie
  pas affichent **le même `CostUsd`** aujourd'hui, même si leurs factures
  réelles différeraient.
- **Ce qui ÉTAIT déjà correct avant la Passe 4 (vérifié, pas supposé)** :
  les tokens de cache (`CacheReadInputTokens`/`CacheCreationInputTokens`)
  n'étaient jamais mélangés dans `InputTokens` — champs distincts dans
  `TokenUsageEvent` et `TokenAnalyticsSummary`, jamais additionnés
  ensemble (vérifié par lecture de `RecordTokenUsage`, et par le test
  `TestTokenAnalyticsTracksRealCacheTokens`). La demande "n'assimile pas
  les tokens lus depuis le cache aux tokens d'entrée facturables au
  tarif normal" était donc déjà satisfaite.

### Correctif (Passe 4) : infrastructure de tarification explicite, sans tarif inventé

- **Fichiers ajoutés/modifiés** :
  `src/Auren.Contracts/ModelRouting/ModelPricing.cs` (nouveau —
  `ModelPricing`, `TokenCostResult`, `TokenCostCalculator`),
  `ModelRoutingModels.cs` (`ModelProviderProfile.Pricing`, optionnel),
  `ModelRouter.cs` (`RecordTokenUsage` utilise maintenant le calculateur),
  `TokenAnalyticsCollector.cs` (`CostCalculationStatus` : `Unknown` /
  `PartiallyKnown` / `Known`, agrégé dans `TokenAnalyticsSummary`).
- **Ce qui a changé concrètement** : `CostUsd` est maintenant calculé à
  partir des **compteurs réels de tokens de l'appel** (entrée, sortie,
  lecture cache, création cache) multipliés par un tarif **configuré
  explicitement par le fournisseur**, chaque bucket à son propre tarif —
  jamais de double comptage (confirmé : `input_tokens` d'Anthropic
  exclut déjà les tokens de cache, recherche web de cette passe, voir
  sources). **Aucun tarif réel n'a été inventé** : `ModelPricing` reste
  `null` pour tout fournisseur réel (Anthropic, Ollama) tant que
  l'utilisateur ne configure pas de vrais tarifs datés et sourcés — dans
  ce cas, le coût est explicitement `Unknown` (jamais un `0` silencieux
  pris pour "gratuit"). Seul `LocalStubProvider` a un tarif configuré
  (`0` sur les quatre taux), parce que c'est un **fait structurel** vérifié
  par lecture de son code (`CompleteAsync` ne fait aucun appel réseau),
  pas un prix de marché deviné.
- **`CostPerCall` conservé, sens clarifié** : reste utilisé tel quel pour
  le classement par coût (`ModelRouter.Rank`) et pour `AvoidedCostUsd` —
  les deux répondent à "que choisir avant l'appel", une question qui n'a
  pas de vrais compteurs de tokens à sa disposition (l'alternative n'a
  jamais été appelée). `CostUsd`/`CostStatus` répondent à une question
  différente ("qu'a réellement coûté CET appel"), documentée comme
  distincte dans le code.
- **Gain attendu** : aucune économie de tokens par ce correctif lui-même
  — c'est de la fiabilisation de mesure, prérequis explicite de cette
  passe.
- **Risque** : très faible — tous les ajouts sont additifs
  (`Pricing` nullable, `CostStatus` est `required` mais seulement 6
  sites de construction existants à mettre à jour, tous mis à jour et
  revérifiés).
- **Coût d'implémentation** : fait.
- **Validation** : 9 nouveaux tests —
  7 purs sur `TokenCostCalculator` (entrée+sortie connues, lecture
  cache, création cache, tarif absent → `Unknown` avec buckets nommés,
  tarif partiel → `PartiallyKnown`, zéro tokens avec tarif → `Known`
  à 0 distinct de `Unknown` à 0, absence de double comptage
  entrée/cache à tarifs différents) + 1 test de bout en bout au niveau
  du routeur (`CostUsd` reflète `Pricing`, pas `CostPerCall`, sur une
  vraie réponse HTTP simulée) + 1 test `TokenAnalyticsCollector` déjà
  existant revérifié compatible. **Exécutés réellement** : tous `[PASS]`.

## B-6 (correction) — Le cache de prompt du résumeur est correctement câblé mais le préfixe concerné est probablement trop court pour être réellement mis en cache

- **Catégorie** : B (moteur AUREN) — correction d'un gain précédemment
  surestimé ("ne prétends pas qu'une optimisation est rentable sans
  comparer ses coûts et ses économies").
- **Fichiers** : `src/Auren.Contracts/Context/HierarchicalSummarizer.cs`.
- **Constat (recherche documentaire, pas un appel API réel — aucune clé
  disponible ici)** : la documentation publique d'Anthropic et plusieurs
  fournisseurs de gateway (vérifié par recherche web cette session,
  sources ci-dessous) indiquent une **taille minimale de préfixe
  cacheable d'environ 1024 tokens pour les modèles classe
  Sonnet/Opus, et 2048 tokens pour les modèles classe Haiku** — en
  dessous, `cache_control` est accepté sans erreur mais **n'active aucune
  mise en cache réelle**. L'instruction fixe isolée par B-6
  ("Summarize the following text in approximately N characters,
  preserving the key facts. Return only the summary, nothing else.") fait
  environ 25-30 tokens — bien en dessous de ce seuil, pour n'importe
  quelle famille de modèle Claude.
- **Conséquence** : le gain décrit dans le finding B-6 original
  ("réel mais non quantifié") était optimiste. Avec le texte exact
  d'aujourd'hui, le cache ne s'active probablement **jamais** en
  pratique — `CacheReadInputTokens`/`CacheCreationInputTokens`
  resteraient à 0 même en appel réel. Le changement reste net positif
  (aucune régression, architecture correcte pour un futur préfixe
  système réellement volumineux dans une vraie boucle multi-tours — voir
  B-4), mais **ne doit pas être présenté comme une économie actuelle**.
- **Risque fonctionnel** : nul — vérifié par les tests existants
  (contenu final envoyé au modèle inchangé).
- **Non corrigé délibérément** : forcer le préfixe à dépasser le seuil
  minimal (par du texte de remplissage) ferait payer la création d'une
  entrée de cache pour un bénéfice quasi nul — ce serait une régression
  nette, pas une économie.
- **Coût d'implémentation** : correction documentaire uniquement.

Sources (recherche web, non officielles Anthropic — à vérifier contre la documentation Anthropic elle-même avant de s'y fier pour une décision de production) :
- [Prompt caching — Keywords AI docs](https://docs.keywordsai.co/features/generation/prompt-caching)
- [Chat completions prompt caching — TrueFoundry docs](https://www.truefoundry.com/docs/ai-gateway/chat-completions-prompt-caching)
- [Anthropic context window — fast.io](https://fast.io/resources/anthropic-context-window/)

---

# Passe 4 — fiabilisation des coûts et recherche d'économies (2026-10-13, suite)

B-9 ci-dessus est le livrable principal de cette passe (infrastructure de
tarification). Ce qui suit est la seule économie réelle (pas seulement
une fiabilisation de mesure) trouvée en cherchant explicitement dans le
chemin d'exécution réel.

## B-10 — Un retry pour une erreur de configuration qui ne peut jamais réussir

- **Catégorie** : B (moteur AUREN) — "éviter les retries qui ne peuvent
  pas réussir" (demande explicite de cette passe).
- **Fichiers** : `src/Auren.Contracts/ResilientExecutor.cs`.
- **Cause démontrée** : `ResilientExecutor.NonRetryablePrefixes` excluait
  déjà `policy_denied`, `kill_switch_engaged`, `category_frozen` du
  retry — mais pas `provider_not_configured` (absence de clé API/
  identifiants, voir `AnthropicCloudProvider`/`UnconfiguredCloudProvider`),
  qui est pourtant exactement de la même nature : une erreur de
  configuration statique, pas une panne transitoire. Résultat mesuré en
  exécutant réellement le programme (`dotnet run --project src/Auren.Core`,
  avant/après, `git stash` isolé sur ce seul fichier) : **avant**, chaque
  fournisseur cloud non configuré produisait 2 tentatives
  ("Attempt 1/2"... "Attempt 2/2"... "failed: provider_not_configured")
  avec un backoff entre les deux ; **après**, une seule tentative,
  suivie d'un rejet explicite et loggé ("failed with a non-retryable
  result... not retrying, not counted against the circuit breaker").
  Confirmé sur les deux fournisseurs cloud du programme de démo
  (`cloud-premium`, `cloud-fast`).
- **Optimisation faite** : ajout de `"provider_not_configured"` à
  `NonRetryablePrefixes`.
- **Gain mesuré (réel)** : 2 tentatives → 1 tentative par appel à un
  fournisseur non configuré, soit un cycle de retry + backoff
  intégralement évité à chaque fois. **Zéro token économisé** — ni
  l'ancien ni le nouveau comportement ne font d'appel HTTP réel pour
  cette erreur précise (`AnthropicCloudProvider`/`UnconfiguredCloudProvider`
  renvoient l'erreur avant tout appel réseau) — c'est un gain de temps et
  de cycles, pas d'argent ni de tokens, et il est présenté comme tel.
- **Régression découverte et corrigée dans la foulée** : ce changement a
  fait échouer 2 tests existants
  (`TestModelRouterFailoverToLocalWhenCloudFails`,
  `TestModelRouterZeroCloudModeIsStructural`), qui vérifiaient que le
  disjoncteur (`CircuitBreaker`) comptait bien cette erreur comme un
  échec. C'est maintenant délibérément faux — une erreur de configuration
  n'est pas une preuve d'indisponibilité du fournisseur (même logique
  déjà appliquée à `policy_denied`), donc ne doit plus faire s'ouvrir le
  disjoncteur. Les deux tests ont été corrigés pour vérifier le nouveau
  comportement correct (disjoncteur fermé, zéro échec comptabilisé) tout
  en conservant leur véritable objet (le failover a bien lieu, l'échec
  n'est pas silencieusement avalé — toujours vérifié). Aucun test n'a été
  neutralisé pour masquer un échec ; les deux ont été réexécutés et
  repassent au vert après correction.
- **Risque** : très faible — `ResilientExecutor` est une infrastructure
  partagée (utilisée aussi pour les appels d'outils et la supervision de
  processus), mais la chaîne `"provider_not_configured"` est spécifique
  au routage de modèles et ne peut pas entrer en collision avec le
  vocabulaire d'erreur d'un autre sous-système.
- **Coût d'implémentation** : fait (1 ligne) + 2 tests corrigés.
- **Validation** : build (0 warning/0 erreur) et 192/192 tests verts
  (106 `Auren.Contracts.Tests` + 86 répartis sur les 6 autres projets),
  incluant les 2 tests corrigés et revérifiés.

## Autres pistes de la passe 3, examinées et écartées (pas de preuve de gain réel)

- **Retries coûteux (`ResilientExecutor`, `provider_not_configured`)** :
  confirmé que ce cas précis échoue sans jamais faire d'appel HTTP — un
  retry sur cette erreur coûte du temps (négligeable), zéro token. Pas
  touché : la mission cible les tokens/coûts, pas la latence, et ce
  mécanisme de retry est par ailleurs partagé et déjà bien testé
  (capability 026) — le modifier sans preuve de coût en tokens serait un
  changement non justifié.
- **Double comptage** : vérifié par lecture — `RecordTokenUsage` n'est
  appelé qu'une seule fois par `RouteAsync` réussi (juste avant le
  `return`), jamais pour une tentative intermédiaire ayant échoué.
  Aucun risque de double comptage dans le code actuel.
- **Risque résiduel documenté, non corrigé** : un timeout côté client
  après que le fournisseur a déjà commencé à traiter une requête (donc
  potentiellement déjà facturée côté fournisseur) suivi d'un retry
  pourrait, en théorie, faire payer deux fois la même requête. Aucune clé
  d'idempotence n'est implémentée ici. Non corrigé : nécessiterait de
  vérifier le support réel de l'idempotence côté Anthropic, hors de
  portée de cette passe sans accès API.
- **Répétitions instructions/mémoire/outils** : relu `ContextBuilder` et
  `ContextBudgetRequest` — `SystemPrompt`, `MemorySnippets`,
  `HistoryTurns`, `ToolDescriptions` restent des listes distinctes,
  aucune duplication structurelle trouvée.
- **Données inutiles transmises au fournisseur** : relu le corps de
  requête construit par `AnthropicCloudProvider` — `Messages` (un seul
  message utilisateur), `System` (optionnel), `MaxTokens`. Rien
  d'superflu identifié.

---

# Passe 5 — réduction réelle des tokens et des appels LLM (2026-10-13, suite)

## B-11 — `ContextBuilder` résumait des blocs qui tenaient déjà dans le budget, sans jamais vérifier si c'était nécessaire

- **Catégorie** : B (moteur AUREN) — **la première vraie économie de
  tokens de cet audit** (les passes précédentes étaient de
  l'instrumentation ou des corrections de fiabilité).
- **Fichiers** : `src/Auren.Core/ContextBuilder.cs`.
- **Cause démontrée** : `BuildFromSearchResultAsync` décidait de
  résumer un bloc **uniquement** sur un seuil par bloc
  (`block.EstimatedTokens > request.SummarizeAboveTokens`), sans jamais
  vérifier si le budget mémoire global (calculé ensuite par
  `ContextBudgetBuilder`) avait réellement besoin que quoi que ce soit
  soit raccourci. Plusieurs blocs individuellement "trop gros" peuvent
  tenir sans problème dans un budget généreux une fois mis ensemble —
  dans ce cas, chaque résumé est un vrai appel modèle qui n'achète rien
  (le contenu complet serait passé de toute façon).
- **Optimisation faite** : avant de résumer quoi que ce soit, le contenu
  brut (non résumé) est maintenant passé une fois à
  `ContextBudgetBuilder.Build` (la même fonction réelle, déjà testée,
  pas une réplique de sa logique). Si l'allocation Mémoire qui en
  résulte n'est pas tronquée (`Truncated == false`), ce plan **est** la
  bonne réponse — utilisé tel quel, zéro appel de résumé. Seulement si
  le contenu brut ne tient vraiment pas, le code retombe exactement sur
  le comportement par bloc déjà existant et déjà testé.
- **Gain mesuré (réel, pas estimé)** — même programme, même exécution,
  avant/après, `git stash` isolé sur ce seul fichier :

  | | Avant | Après |
  |---|---|---|
  | Appels résumeur dans la démo "context pipeline" | 5 | **0** |
  | Événements routeur enregistrés (programme entier) | 12 | **7** |
  | Tokens du plan final (démo "context pipeline") | 237 | 156 |

  Soit **5 appels modèle réellement évités** sur cette seule exécution —
  pas une estimation, un comptage réel avant/après sur le même code,
  le même contenu, le même budget. (La baisse du total de tokens du plan
  final, 237→156, est spécifique à `LocalStubProvider` dans ce bac à
  sable — son texte canné de substitution est plus long que le contenu
  réel qu'il remplaçait ; avec un vrai résumeur, la baisse de tokens du
  plan serait dans l'autre sens, mais le nombre d'appels évités, 5→0,
  est indépendant du fournisseur.)
- **Risque fonctionnel** : nul dans le cas "ne tient pas" (comportement
  identique à avant, mêmes tests). Dans le cas "tient déjà" : le contenu
  complet, non résumé, est envoyé — c'est une amélioration de qualité
  (plus de détail préservé), pas une dégradation, puisque par
  définition le budget avait de la place.
- **Coût d'implémentation** : fait (~45 lignes, une seule fonction).
- **Validation** : 2 nouveaux tests —
  `TestContextBuilderSkipsSummarizationWhenContentAlreadyFitsBudget`
  (compteur d'appels réel à 0 quand le contenu tient) et
  `TestContextBuilderStillSummarizesWhenContentGenuinelyExceedsBudget`
  (garde de non-régression : le résumé a toujours lieu quand c'est
  réellement nécessaire, compteur d'appels réel > 0). Les deux
  utilisent un `IModelProvider` qui compte ses propres appels plutôt que
  de déduire le comportement d'un champ indirect. **Exécutés réellement,**
  `[PASS]`. Les deux tests existants qui dépendaient de ce chemin
  (`TestContextBuilderFullPipeline`,
  `TestContextBuilderProgressiveStopsWhenBudgetFilled`) continuent de
  passer tels quels — ils ont simplement cessé d'exercer le résumé en
  conditions réelles (leur contenu de test tient désormais dans le
  budget), ce que les deux nouveaux tests ci-dessus couvrent
  explicitement à la place.

## Autres pistes de la passe 5, examinées et écartées

- **Routage vers un modèle local** : déjà le comportement par défaut de
  `RoutingPriority.Cost` (confirmé par les tests `model router *`
  existants) — rien à ajouter, ce n'est pas une piste orpheline.
- **Cache** : revu une dernière fois à la lumière de B-6 (correction) —
  aucun nouveau point d'intégration réel trouvé qui n'exigerait soit une
  boucle multi-tours fictive, soit un préfixe artificiellement gonflé
  pour dépasser le seuil minimal. Non touché, conformément à la
  contrainte explicite de cette passe.
- **Retries/replis superflus** : déjà traité en Passe 4 (B-10) ; rien de
  nouveau trouvé en relisant `ResilientExecutor`/`ModelRouter` cette
  passe.

## C-1 — Pas de constat de gaspillage CPU/RAM/réseau distinct mesuré (côté AUREN)

- **Catégorie** : C (ressources).
- **Constat honnête, mis à jour (Passe 4)** : un SDK .NET est maintenant
  installé et le programme a été exécuté réellement plusieurs fois (voir
  B-8, B-9, B-10), mais **sans profileur attaché** — rien de ce qui a été
  mesuré ici est une mesure CPU/RAM du processus `Auren.Core` lui-même.
  `ProcessSupervisor`/`CircuitBreaker`/`ResilientExecutor` existent déjà
  et couvrent une partie de la section 6 (timeouts, retries, circuit
  breakers) — vérifiés par lecture de code et par les tests, pas par
  profiling dédié.
- **Observation incidente, sans rapport avec AUREN** : au cours de cette
  passe, des dizaines de processus serveur MSBuild/VBCSCompiler
  (`dotnet build`/`dotnet run` avec réutilisation de nœud activée par
  défaut) se sont accumulés dans ce bac à sable au fil des commandes
  répétées jusqu'à épuiser la RAM (`free -h` : ~60 Mo libres, swap
  pleine) et faire échouer un build par manque de mémoire. Corrigé en
  tuant les processus accumulés et en désactivant la réutilisation de
  nœud (`-nodeReuse:false` / `MSBUILDDISABLENODEREUSE=1`) pour le reste
  de la session. C'est un comportement de l'outillage de build .NET dans
  ce bac à sable, pas un gaspillage de ressources par le code d'AUREN —
  noté ici pour la traçabilité, pas comme un finding sur le produit.
- Aucune action prise sur le profiling CPU/RAM réel d'AUREN ; à reprendre
  quand une mesure dédiée (sur la machine de l'utilisateur, avec un vrai
  profileur) sera possible.

---

## Priorisation

| ID | Catégorie | Gain | Confiance | Risque | Effort | Statut |
|---|---|---|---|---|---|---|
| B-11 | Moteur | **Réel, mesuré : 5 appels modèle évités sur la démo (12→7)** | Élevée (mesuré) | Nul | Faible | ✅ Fait et vérifié |
| B-7 | Moteur | Instrumentation critique (débloque la mesure réelle) | Élevée | Très faible | Faible | ✅ Fait et vérifié |
| B-8 | Moteur | Instrumentation (0 direct, visibilité 1→12 événements mesurée) | Élevée | Nul | Faible | ✅ Fait et vérifié |
| B-9 | Moteur | Fiabilisation de mesure (0 économie directe) | Élevée | Très faible | Moyen | ✅ Fait et vérifié |
| A-1 | Dev-time | Élevé | Moyenne | Nul | Fait | ✅ Fait |
| B-1 | Moteur | Élevé | Élevée | Faible | Faible | ✅ Fait et vérifié |
| B-10 | Moteur | Faible (temps, 0 token) | Élevée (mesuré) | Très faible | Faible | ✅ Fait et vérifié |
| B-6 | Moteur | Probablement nul aujourd'hui (préfixe sous le seuil minimal) | Élevée (mécanisme) | Nul (vérifié) | Faible | ✅ Fait, gain corrigé à la baisse |
| B-5 | Moteur | Instrumentation (0 direct) | Élevée | Très faible | Faible | ✅ Fait et vérifié |
| B-4 | Moteur | Élevé (une fois câblé en boucle multi-tours) | Élevée (principe) | Nul | Différé | 📋 Partiellement résolu (B-6) |
| A-2 | Dev-time | Moyen-élevé (long terme) | Moyenne | Faible | Moyen | 📋 Documenté |
| B-2 | Moteur | Inconnu | — | Moyen si câblé à la hâte | Moyen | 📋 Documenté, testé en isolation |
| B-3 | Moteur | Nul aujourd'hui / élevé plus tard | — | Nul en l'état | Différé | 📋 Documenté, testé en isolation |
| C-1 | Ressources | — | — | — | — | 📋 Non mesurable ici (profiling dédié) |

Tous les changements de code sont additifs ou strictement bornés (nouveaux
champs nullable/optionnels, un champ `required` ajouté avec 6 sites de
construction existants mis à jour, un paramètre optionnel en dernière
position) — aucun contrat existant (schéma d'outil, API publique, format
de log) n'a été modifié de façon incompatible. **Vérifié par exécution
réelle le 2026-10-13 (cinq passes)** : `dotnet build Auren.sln`
(0 warning/0 erreur) et les 7 projets de test (**194/194 verts, 0
échec** — à comparer aux ~177/178 verts constatés avant la première
passe de cet audit) — voir "Méthode et limites" et
`token-optimization-benchmarks.md` pour le détail de l'installation du
SDK et un bug pré-existant sans rapport découvert au passage.
