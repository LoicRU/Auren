# AUREN — STATUS (mis à jour à chaque livraison)

**Version : v3.10** · **Tests : 178 verts** (0 warning) · **Capacités : ~69 / 326 (~21 %)**
Détail historique, bugs et décisions : voir `README.md`.

## Terminé
| Domaine | Capacités |
|---|---|
| Fondations sécurité/infra (P0) | 001, 006-030 |
| Onboarding UI web + matériel | 031, 032, 033 |
| Context Engineering | 052, 054-062, 079, 081, 082 |
| Model Router + Tool Calling (Anthropic, Ollama) | 063-068 |
| Mémoire | 069, 070, 072-074, 076-078 |
| Fichiers | 097-103 |
| Outils dev | 111-115, 117 |

## Testé sur une vraie machine (machine réelle)
- Ollama local (palier `local-ollama`) : OK
- UI d'onboarding (Preview → Execute → Receipt → Undo) : OK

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
1. **UI (131-134)** : palette de commandes, paramètres, accueil adaptatif — autonome
2. **Email/calendrier (119-130)** : je code, l'utilisateur crée l'app OAuth
3. **Windows natif (083-096)** : je code, l'utilisateur teste en PowerShell
4. **Explorer 140-326** : jamais lues en détail (Marketplace, Platform Adapters, Cross-device…)

## À faire côté utilisateur
- Remplacer le repo par le dernier zip, puis commit/push
- (Optionnel) définir `ANTHROPIC_API_KEY` pour activer les paliers cloud
