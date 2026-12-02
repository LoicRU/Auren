# AUREN — instructions pour Claude Code

Lis ceci en entier (court, exprès) avant de lire autre chose. Ne charge pas
`docs/JOURNAL.md` en entier par défaut : c'est un journal append-only (~130 Ko,
~8000 lignes) de chaque capacité livrée depuis le début du projet. Utile
pour l'historique détaillé d'une capacité précise, inutile comme contexte
par défaut.

## Par où commencer

1. **`STATUS.md`** (racine, ~2 Ko) — état courant : version, tests verts,
   % de capacités faites, ce qui est bloqué et pourquoi, prochaines étapes.
   C'est la source de vérité pour "où en est le projet", pas le journal.
2. Pour une capacité précise (ex. "context budget", "model router") :
   `grep -n "^## Mise à jour" docs/JOURNAL.md` pour lister les sections, puis lire
   uniquement celle(s) qui concerne(nt) la tâche — jamais le fichier entier.
3. Le code lui-même (commentaires XML sur les classes dans `src/`) documente
   le "pourquoi" de chaque capacité, numérotée selon le manuel de 326
   capacités (`AUREN_Manuel_Implementation_Exhaustif_Priorise_v2_2...`, pas
   dans ce dépôt). Un commentaire de classe cite son numéro de capacité —
   cherche ce numéro dans docs/JOURNAL.md seulement si le commentaire ne suffit
   pas déjà.

## Contraintes d'environnement réelles (vérifiées, pas supposées)

- **SDK .NET** : vérifie d'abord (`~/.dotnet/dotnet --version` ou
  `which dotnet`) — il peut déjà être installé par une session
  précédente de ce même bac à sable. Sinon, installe la version EXACTE
  pinnée par `global.json` (actuellement 8.0.130), en installation
  utilisateur sans root, après accord de l'utilisateur :
  ```
  curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  chmod +x /tmp/dotnet-install.sh
  /tmp/dotnet-install.sh --version 8.0.130 --install-dir "$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH"
  ```
  Une fois disponible, `dotnet build`/`dotnet run` fonctionnent
  réellement dans ce bac à sable — ne jamais affirmer qu'un test passe
  sans l'avoir vu passer pour de vrai.
- **Fuite mémoire connue du SDK ici** : des builds/runs répétés sans
  désactiver la réutilisation de nœud MSBuild accumulent des dizaines de
  processus serveur jusqu'à épuiser la RAM (`Cannot allocate memory`).
  Si tu dois lancer `dotnet build`/`dotnet run` plusieurs fois dans la
  même session, mets `DOTNET_CLI_USE_MSBUILD_SERVER=0
  MSBUILDDISABLENODEREUSE=1` dans l'environnement, et tue les processus
  accumulés entre deux runs : `pkill -9 -f "MSBuild.dll|VBCSCompiler.dll"`.
  Vérifie `free -h` si un build échoue avec une erreur mémoire
  inexpliquée.
- **Un test pré-existant plante le process entier** :
  `TestOllamaProviderReportsUnreachableClearly`
  (`tests/Auren.Contracts.Tests`) lève une exception non gérée dans ce
  bac à sable précis — comportement réseau d'un port loopback fermé
  différent de Windows, confirmé pré-existant (identique sur un commit
  bien antérieur à ces audits, via `git stash` — voir
  `docs/audits/token-optimization-benchmarks.md`), pas une régression à
  corriger sans qu'on te le demande. Pour un run propre malgré ça :
  commente temporairement son seul site d'appel dans la liste
  `results.Add((...))`, lance, puis restaure-le à l'identique (vérifie
  avec `git diff` qu'aucune trace ne reste) avant de continuer.
- **Pas d'accès NuGet** depuis ce bac à sable. C'est pour ça que
  `tests/Auren.Core.Tests` n'utilise pas xUnit mais un harnais maison
  (fonctions `Task<(bool, string)>` + liste de résultats dans `Program.cs`).
  Suis ce style pour tout nouveau test dans ce projet plutôt que d'ajouter
  une dépendance de test.
- Audio/micro, automatisation navigateur, Roslyn/AST, embeddings et
  OAuth email/calendrier sont hors de portée du bac à sable (voir le
  tableau "Bloqué" dans `STATUS.md`) — ne pas prétendre les avoir testés.

## Commandes de validation (une seule suffit presque toujours)

- **`dotnet run --project tools/Auren.AcceptanceRunner`** — build la
  solution entière PUIS lance les 8 projets de test d'un coup, affiche
  un verdict "Definition of Done: PASS/FAIL" et écrit
  `acceptance-report.json`. C'est la commande à utiliser par défaut —
  un seul appel d'outil au lieu de 9 (`dotnet build` + 8×
  `dotnet run --project tests/<Nom>`). À cause du test pré-existant
  ci-dessus, `Auren.Contracts.Tests` y apparaît en FAIL (0/0, exit 134)
  sauf si tu as temporairement commenté ce test avant de lancer — c'est
  attendu, pas une alerte.
- Besoin d'isoler UN SEUL projet de test (diagnostic ciblé après une
  modification locale) : `dotnet run --project tests/<Nom> --no-launch-profile`.
- `acceptance-report.json` (racine) est un artefact généré par la
  commande ci-dessus, pas une spécification — régénéré à chaque run, ne
  jamais le lire comme source de vérité figée ni le relire en entier
  (36 Ko) ; `STATUS.md` reste la référence courte pour "où en est le
  projet".

## Comment explorer ce dépôt

- Grep ciblé par symbole/capacité plutôt que lecture de fichiers entiers.
  Les fichiers sous `src/Auren.*/` sont petits (la plupart < 300 lignes) et
  nommés par responsabilité — `Find`/`Grep` par nom suffit presque toujours.
- Un composant par capacité, documenté dans son propre commentaire de
  classe : lis cette classe avant de chercher ailleurs comment elle marche.
- Avant de supposer qu'une capacité est manquante ou orpheline, grep son
  nom de classe dans tout `src/` — certaines classes existent mais ne sont
  pas encore câblées dans `Program.cs` (c'est un fait à vérifier, pas à
  deviner).

## Invariants à préserver (ne jamais contourner pour gagner des tokens ou du temps)

- Policy Engine : toute invocation d'outil ou appel modèle passe par
  `PolicyEngine.Evaluate` + `AuditLog`. Un modèle qui "propose" un appel
  n'est jamais auto-autorisant (`AgentOrchestrator`, `ToolCaller`).
  `FileScopePolicy` reste une deuxième barrière indépendante pour les
  fichiers, même quand le Policy Engine autorise déjà l'appelant.
- Les secrets (clé API, etc.) ne sont jamais logués, jamais mis dans un
  message d'erreur, jamais écrits dans un rapport.
- `EmergencyFreeze` (mode zero-cloud) retire structurellement les
  providers cloud de l'ensemble éligible du `ModelRouter` — ne jamais
  réintroduire un chemin qui contourne ce filtre.
- `ContextBudgetBuilder` est déterministe et versionné (`SchemaVersion`) —
  toute modification de l'algorithme de répartition doit rester
  reproductible (même requête → même plan) et incrémenter la version si le
  résultat change pour une requête existante.
- Ne jamais remplacer une capacité prévue par une version simplifiée pour
  réduire les tokens ; documenter dans `STATUS.md`/le journal plutôt que de
  brider silencieusement.

## Méthode attendue pour une tâche de dev

1. Mesurer/lire le minimum utile avant de modifier (grep ciblé, pas de
   lecture intégrale de docs/JOURNAL.md ou de gros fichiers générés comme
   `acceptance-report.json`).
2. Modifier par lots cohérents ; ne pas réécrire un module stable sans
   bénéfice démontré.
3. Ajouter/adapter les tests du harnais maison concerné ; vérifie-les
   réellement (`tools/Auren.AcceptanceRunner`, voir plus haut) avant
   d'affirmer qu'ils passent — jamais par supposition.
4. Mettre à jour `STATUS.md` (court) plutôt que d'ajouter une nouvelle
   section `docs/JOURNAL.md` à chaque micro-changement si le changement n'est pas
   une capacité livrée au sens du manuel.
5. Résumer ce qui a changé et pourquoi, sans recopier tout le processus
   d'exploration dans la réponse.
