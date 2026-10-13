# AUREN — STATUS (mis à jour à chaque livraison)

**Version : v3.11** · **Tests : 196 verts** (0 warning) · **Capacités : ~72 / 326 (~22 %)**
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
| Email / calendrier (119-130) | demande une app OAuth côté utilisateur |

## Prochaines étapes (par ordre)
1. **Email/calendrier (119-130)** : je code, l'utilisateur crée l'app OAuth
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

## À faire côté utilisateur
- Remplacer le repo par le dernier zip, puis commit/push
- (Optionnel) définir `ANTHROPIC_API_KEY` pour activer les paliers cloud
- (Optionnel) configurer de vrais tarifs Anthropic datés et sourcés dans
  `ModelProviderProfile.Pricing` pour que `CostUsd` cesse d'être `Unknown`
  sur les appels cloud réels
- (Optionnel, non lié à cet audit) `OllamaProvider` : le bug de
  cancellation ci-dessus mérite un vrai fix, mais est hors périmètre ici.
