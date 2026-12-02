# Roadmap

AUREN is built from a design manual of 326 capabilities, plus 30 additional
requirements added later (N-001 to N-030). This page lists
every one of them with its priority and current status, so you can see what
exists, what is missing and where help is welcome. Capability titles are
kept in French, as in the manual; source files cite these numbers in their
class comments.

**112 done · 22 partial · 11 blocked · 181 planned.**
Live details: [`STATUS.md`](STATUS.md).

Priorities: **P0** foundations (required before anything else), **P1** core V1,
**P2** V1 extensions, **P3** later V1, **—** V2 scope.

Want to pick one up? Read [`CONTRIBUTING.md`](CONTRIBUTING.md) and open an
issue first, so the scope can be agreed before you start.

| # | Capability | Priority | Scope | Area | Status |
|---|---|---|---|---|---|
| 001 | Architecture multi-processus Core / Session Agent / Audio / Tools / UI | P0 | V1 | Core | ✅ Done |
| 002 | Convention une fonction métier = un fichier | P0 | V1 | Core | 🟡 Partial: foundations in place (event bus, typed contracts, one file per responsibility) |
| 003 | Contrats de données typés et validation de schéma | P0 | V1 | Core | 🟡 Partial: foundations in place (event bus, typed contracts, one file per responsibility) |
| 004 | Event Bus interne et corrélation des événements | P0 | V1 | Core | 🟡 Partial: foundations in place (event bus, typed contracts, one file per responsibility) |
| 005 | Configuration versionnée et profils d’environnement | P0 | V1 | Core | ⬜ Planned |
| 006 | Coffre-fort de secrets local | P0 | V1 | Security | ✅ Done |
| 007 | Gestion des clés de chiffrement et rotation | P0 | V1 | Security | ✅ Done |
| 008 | Policy Engine central | P0 | V1 | Security | ✅ Done |
| 009 | Niveaux de risque et matrice de permissions | P0 | V1 | Security | ✅ Done |
| 010 | Permissions temporaires / session / permanentes | P0 | V1 | Security | ✅ Done |
| 011 | Action provenance et journal d’audit | P0 | V1 | Security | ✅ Done |
| 012 | Action Receipts et preuve de résultat | P0 | V1 | Security | ✅ Done |
| 013 | Universal Undo / rollback / compensation | P0 | V1 | Security | ✅ Done |
| 014 | Kill Switch général | P0 | V1 | Security | ✅ Done |
| 015 | Emergency Freeze réseau / agents / remote | P0 | V1 | Security | ✅ Done |
| 016 | Base de données locale et schéma versionné | P0 | V1 | Core | ✅ Done |
| 017 | Migrations DB et rollback de migration | P0 | V1 | Core | ✅ Done |
| 018 | Détection de corruption et réparation DB | P0 | V1 | Core | ✅ Done |
| 019 | Backups chiffrés et snapshots | P0 | V1 | Core | ✅ Done |
| 020 | RTO / RPO et restauration après incident | P0 | V1 | Core | ✅ Done |
| 021 | Crash recovery et reprise après coupure brutale | P0 | V1 | Core | ✅ Done |
| 022 | Scheduler / Priority Engine | P0 | V1 | Core | ✅ Done |
| 023 | Resource Governor CPU/GPU/RAM/VRAM | P0 | V1 | Core | ✅ Done |
| 024 | Verrous de ressources et prévention des races | P0 | V1 | Core | ✅ Done |
| 025 | Backpressure et files de tâches bornées | P0 | V1 | Core | ✅ Done |
| 026 | Retry, timeouts et circuit breakers | P0 | V1 | Core | ✅ Done |
| 027 | Health checks et watchdog | P0 | V1 | Core | ✅ Done |
| 028 | Logs structurés et redaction de secrets | P0 | V1 | Core | ✅ Done |
| 029 | Diagnostic bundle reproductible | P0 | V1 | Core | ✅ Done |
| 030 | Tests d’acceptation et Definition of Done automatisée | P0 | V1 | Core | ✅ Done |
| 031 | Onboarding initial sans terminal | P1 | V1 | UX | ✅ Done |
| 032 | Détection et benchmark du matériel | P1 | V1 | Core | ✅ Done |
| 033 | Matrice de compatibilité et fallbacks automatiques | P1 | V1 | Core | ✅ Done |
| 034 | Wake Word local configurable | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 035 | Calibration microphone et bruit ambiant | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 036 | Voice Match / enrôlement du locuteur | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 037 | Speaker verification et niveaux de confiance | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 038 | VAD - détection début/fin de parole | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 039 | Capture audio streaming | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 040 | STT streaming avec transcription partielle | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 041 | Détection de langue et override manuel | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 042 | Fallback STT local/cloud | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 043 | TTS streaming | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 044 | Identité vocale AUREN cohérente | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 045 | Routeur TTS local/cloud/premium | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 046 | Barge-in et interruption instantanée | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 047 | Mode conversation continue | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 048 | Push-to-talk global | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 049 | Whisper Mode / réponses discrètes | P1 | V1 | Voice | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 050 | Sessions conversationnelles persistantes | P1 | V1 | AI & context | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 051 | Continuation texte / voix / mobile / PC | P1 | V1 | AI & context | 🟡 Partial: offline STT (whisper.cpp) and TTS (Piper) engines only |
| 052 | Context Builder minimal | P1 | V1 | AI & context | ✅ Done |
| 053 | Token Budget dynamique | P1 | V1 | AI & context | ⬜ Planned |
| 054 | Context relevance scoring | P1 | V1 | AI & context | ✅ Done |
| 055 | Hierarchical summarization | P1 | V1 | AI & context | ✅ Done |
| 056 | Progressive retrieval | P1 | V1 | AI & context | ✅ Done |
| 057 | Context deduplication | P1 | V1 | AI & context | ✅ Done |
| 058 | Prompt caching et contexte stable | P1 | V1 | AI & context | ✅ Done |
| 059 | Tool-result compression | P1 | V1 | AI & context | ✅ Done |
| 060 | Cold / Warm / Hot context storage | P1 | V1 | AI & context | ✅ Done |
| 061 | Response budget et early exit | P1 | V1 | AI & context | ✅ Done |
| 062 | Token analytics et coût évité | P1 | V1 | Stats | ✅ Done |
| 063 | Model Router local/cloud | P1 | V1 | AI & context | ✅ Done |
| 064 | Routage par qualité / coût / latence / confidentialité | P1 | V1 | AI & context | ✅ Done |
| 065 | Failover de provider et mode dégradé | P1 | V1 | AI & context | ✅ Done |
| 066 | Zero-cloud mode | P1 | V1 | AI & context | ✅ Done |
| 067 | Tool Calling structuré et validation des arguments | P1 | V1 | AI & context | ✅ Done |
| 068 | Prompt injection isolation des contenus externes | P1 | V1 | Security | ✅ Done |
| 069 | Mémoire court terme | P1 | V1 | Memory | ✅ Done |
| 070 | Mémoire épisodique | P1 | V1 | Memory | ✅ Done |
| 071 | Mémoire sémantique | P1 | V1 | Memory | ⛔ Blocked: needs embeddings |
| 072 | Préférences utilisateur | P1 | V1 | Memory | ✅ Done |
| 073 | Mémoire projets / personnes / décisions / objectifs | P1 | V1 | Memory | ✅ Done |
| 074 | Provenance et confiance des mémoires | P1 | V1 | Memory | ✅ Done |
| 075 | Temporal validity et fraîcheur mémoire | P1 | V1 | Memory | ⬜ Planned |
| 076 | Pin / expire / quarantine / delete memory | P1 | V1 | Memory | ✅ Done |
| 077 | Memory conflict resolver | P1 | V1 | Memory | ✅ Done |
| 078 | Memory consolidation et compression | P1 | V1 | Memory | ✅ Done |
| 079 | Context Graph / Tree | P1 | V1 | Memory | ✅ Done |
| 080 | Index sémantique et embeddings | P1 | V1 | Memory | ⛔ Blocked: needs embeddings |
| 081 | Versionnement du Context Graph | P1 | V1 | Memory | ✅ Done |
| 082 | Life Search dans mémoire / fichiers / conversations | P1 | V1 | Memory | ✅ Done |
| 083 | Vision écran et capture contrôlée | P1 | V1 | Windows | ✅ Done |
| 084 | OCR / accessibility tree / compréhension UI | P1 | V1 | Windows | ✅ Done |
| 085 | Zones privées écran et redaction avant cloud | P1 | V1 | Security | ✅ Done |
| 086 | Détection fenêtre active et contexte application | P1 | V1 | Windows | ✅ Done |
| 087 | Ouverture / fermeture / focus applications | P1 | V1 | Windows | ✅ Done |
| 088 | Gestion fenêtres et multi-écrans | P1 | V1 | Windows | ✅ Done |
| 089 | Contrôle volume global et par application | P1 | V1 | Windows | ✅ Done |
| 090 | Power profile et modes Gaming / Work / Idle | P1 | V1 | Windows | ✅ Done |
| 091 | Verrouillage / veille / redémarrage / arrêt | P1 | V1 | Windows | ✅ Done |
| 092 | Processus : inspection et arrêt sécurisé | P1 | V1 | Windows | ✅ Done |
| 093 | Privilege Broker pour actions administrateur | P1 | V1 | Security | ✅ Done |
| 094 | Windows Hello pour validation sensible | P1 | V1 | Security | ✅ Done |
| 095 | Comportement sous écran verrouillé et UAC Secure Desktop | P1 | V1 | Security | ✅ Done |
| 096 | Multi-session / multi-utilisateur Windows | P1 | V1 | Security | ✅ Done |
| 097 | Fichiers : lecture / création / édition | P1 | V1 | Files | ✅ Done |
| 098 | Recherche de fichiers par métadonnées et contenu | P1 | V1 | Files | ✅ Done |
| 099 | Versions temporaires et backups avant modification | P1 | V1 | Files | ✅ Done |
| 100 | Corbeille / suppression protégée / restauration | P1 | V1 | Files | ✅ Done |
| 101 | ZIP / archives avec protection path traversal et zip bombs | P1 | V1 | Files | ✅ Done |
| 102 | Scopes de dossiers et Never-Touch zones | P1 | V1 | Security | ✅ Done |
| 103 | Quota disque AUREN et auto-cleanup sûr | P1 | V1 | Files | ✅ Done |
| 104 | Navigateur : tabs / navigation / lecture structurée | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 105 | Automatisation navigateur contrôlée | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 106 | Téléchargements et vérification de fichiers | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 107 | Formulaires : preview avant soumission | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 108 | Sessions authentifiées navigateur contrôlées | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 109 | Protection phishing et domaines suspects | P1 | V1 | Security | ⛔ Blocked: needs a browser automation package |
| 110 | Recherche web multi-source et citations | P1 | V1 | Browser | ⛔ Blocked: needs a browser automation package |
| 111 | Assistant développement : détection stack / repo | P1 | V1 | Dev tools | ✅ Done |
| 112 | Git status / diff / branches / commits | P1 | V1 | Dev tools | ✅ Done |
| 113 | Run / build / test / lint / typecheck | P1 | V1 | Dev tools | ✅ Done |
| 114 | Diagnostic logs et erreurs de build | P1 | V1 | Dev tools | ✅ Done |
| 115 | Patches sécurisés avec preview diff | P1 | V1 | Dev tools | ✅ Done |
| 116 | Code intelligence ciblée AST / symbol index / call graph | P1 | V1 | Dev tools | ⛔ Blocked: needs Roslyn |
| 117 | Secret detector et sécurité repository | P1 | V1 | Security | ✅ Done |
| 118 | Impact analysis et regression memory | P1 | V1 | Dev tools | ⛔ Blocked: needs Roslyn |
| 119 | Email : recherche et lecture | P1 | V1 | Email & calendar | ✅ Done |
| 120 | Email : pièces jointes sécurisées | P1 | V1 | Email & calendar | ✅ Done |
| 121 | Email : génération de brouillon | P1 | V1 | Email & calendar | ✅ Done |
| 122 | Email : preview / confirmation / envoi idempotent | P1 | V1 | Email & calendar | ✅ Done |
| 123 | Email : labels / archive / triage | P1 | V1 | Email & calendar | ✅ Done |
| 124 | Détection urgent / action / info / newsletter / suspect | P1 | V1 | Email & calendar | ✅ Done |
| 125 | Détection commitments et follow-up | P1 | V1 | Email & calendar | ✅ Done |
| 126 | Calendrier : lecture / recherche / free-busy | P1 | V1 | Email & calendar | ✅ Done |
| 127 | Calendrier : création / modification avec preview | P1 | V1 | Email & calendar | ✅ Done |
| 128 | Détection de conflits et fuseaux horaires | P1 | V1 | Email & calendar | ✅ Done |
| 129 | Briefing quotidien agenda + emails + missions + PC | P1 | V1 | Email & calendar | ✅ Done |
| 130 | Meeting Prep Pack | P1 | V1 | Email & calendar | ✅ Done |
| 131 | UI Desktop Cinematic Intelligence | P1 | V1 | UX | ✅ Done |
| 132 | Accueil adaptatif et champ Que puis-je faire ? | P1 | V1 | UX | ✅ Done |
| 133 | Palette universelle / Command Bar | P1 | V1 | UX | ✅ Done |
| 134 | Paramètres structurés et recherche naturelle | P1 | V1 | UX | ⬜ Planned |
| 135 | Basic / Advanced / Developer UI levels | P1 | V1 | UX | ⬜ Planned |
| 136 | Suggestions Inbox | P1 | V1 | UX | ⬜ Planned |
| 137 | États loading / error / offline / degraded | P1 | V1 | UX | ⬜ Planned |
| 138 | Accessibilité clavier / lecteur écran / réduction animations | P1 | V1 | UX | ⬜ Planned |
| 139 | Silent UI Mode gaming / film / screen-share | P1 | V1 | UX | ⬜ Planned |
| 140 | Planner en DAG et dépendances de mission | P2 | V1 | Agents | ⬜ Planned |
| 141 | Mission journal / checkpoints / reprise | P2 | V1 | Agents | ⬜ Planned |
| 142 | Budgets temps / coût / actions / risque | P2 | V1 | Agents | ⬜ Planned |
| 143 | Outcome Verification | P2 | V1 | Agents | ⬜ Planned |
| 144 | Agents spécialisés architect / dev / test / reviewer / research | P2 | V1 | Agents | ⬜ Planned |
| 145 | Permissions temporaires par agent | P2 | V1 | Security | ⬜ Planned |
| 146 | Consensus / Critic / Devil Advocate / Fact Checker | P2 | V1 | Agents | ⬜ Planned |
| 147 | Second-Agent Review actions critiques | P2 | V1 | Security | ⬜ Planned |
| 148 | Simulation / Dry Run de mission | P2 | V1 | Agents | ⬜ Planned |
| 149 | Shadow Execution parallèle sans effet | P2 | V1 | Agents | ⬜ Planned |
| 150 | Détection de boucle agentique | P2 | V1 | Security | ⬜ Planned |
| 151 | Disposable Sandbox / VM pour opérations risquées | P2 | V1 | Security | ⬜ Planned |
| 152 | Routines en langage naturel | P2 | V1 | Automation | ⬜ Planned |
| 153 | Éditeur visuel de routines | P2 | V1 | Automation | ⬜ Planned |
| 154 | Triggers schedule / app / file / email / event / système | P2 | V1 | Automation | ⬜ Planned |
| 155 | Workflow history / dry-run / rollback | P2 | V1 | Automation | ⬜ Planned |
| 156 | Shadow Mode observation opt-in | P2 | V1 | Automation | ⬜ Planned |
| 157 | Proposition automatique d’automatisations | P2 | V1 | Automation | ⬜ Planned |
| 158 | Teach AUREN par démonstration | P2 | V1 | Automation | ⬜ Planned |
| 159 | Workflow ROI et temps gagné estimé | P2 | V1 | Stats | ⬜ Planned |
| 160 | Objectifs long terme et Goal Graph | P2 | V1 | Goals | ⬜ Planned |
| 161 | Goal Drift Detection | P2 | V1 | Goals | ⬜ Planned |
| 162 | Decision Journal | P2 | V1 | Goals | ⬜ Planned |
| 163 | Dependency Graph objectifs / projets | P2 | V1 | Goals | ⬜ Planned |
| 164 | Opportunity Detector / Next Best Action | P2 | V1 | Goals | ⬜ Planned |
| 165 | Timeline sémantique | P2 | V1 | Memory | ✅ Done |
| 166 | Session Replay | P2 | V1 | Memory | ⬜ Planned |
| 167 | Work Snapshots et interruption recovery | P2 | V1 | Memory | ⬜ Planned |
| 168 | What changed since... | P2 | V1 | Memory | ⬜ Planned |
| 169 | PC Health CPU/GPU/RAM/stockage/réseau/température | P2 | V1 | Windows | ⬜ Planned |
| 170 | Self-healing et mode dégradé | P2 | V1 | Windows | ⬜ Planned |
| 171 | Storage Map et gros fichiers | P2 | V1 | Files | ✅ Done |
| 172 | Détection doublons / quasi-doublons | P2 | V1 | Files | ✅ Done |
| 173 | Smart Downloads | P2 | V1 | Files | ⬜ Planned |
| 174 | Clipboard Intelligence | P2 | V1 | Files | ⬜ Planned |
| 175 | Clipboard Secret Guard | P2 | V1 | Security | ⬜ Planned |
| 176 | Cross-device clipboard | P2 | V1 | Mobile & remote | ⬜ Planned |
| 177 | Universal Inbox | P2 | V1 | Email & calendar | ⬜ Planned |
| 178 | Personal CRM / relation timeline | P2 | V1 | Email & calendar | ✅ Done |
| 179 | Transcription de réunion | P2 | V1 | Email & calendar | ⬜ Planned |
| 180 | Résumé réunion / décisions / tâches / owners | P2 | V1 | Email & calendar | ⬜ Planned |
| 181 | Task resurrection / loose ends | P2 | V1 | Email & calendar | ⬜ Planned |
| 182 | Smart Mail Snooze | P2 | V1 | Email & calendar | ⬜ Planned |
| 183 | Assisted Inbox Zero | P2 | V1 | Email & calendar | ⬜ Planned |
| 184 | Newsletter cleanup suggestions | P2 | V1 | Email & calendar | ⬜ Planned |
| 185 | Stats interactions / sessions / catégories / outils | P2 | V1 | Stats | ✅ Done |
| 186 | Stats latence STT/LLM/TTS/outils | P2 | V1 | Stats | ✅ Done |
| 187 | Stats mémoire et qualité retrieval | P2 | V1 | Stats | ✅ Done |
| 188 | Privacy Score et stats local/cloud | P2 | V1 | Stats | ✅ Done |
| 189 | Temps net gagné et ROI | P2 | V1 | Stats | ⬜ Planned |
| 190 | AUREN Wrapped semaine/mois/année | P2 | V1 | Stats | ⬜ Planned |
| 191 | Automation Heatmap | P2 | V1 | Stats | ⬜ Planned |
| 192 | Confidence Dashboard | P2 | V1 | Stats | ⬜ Planned |
| 193 | AUREN Brain Dashboard | P2 | V1 | Stats | ⬜ Planned |
| 194 | Companion mobile conversation texte/voix | P2 | V1 | Mobile & remote | ⬜ Planned |
| 195 | Companion mobile état PC / missions / notifications | P2 | V1 | Mobile & remote | ⬜ Planned |
| 196 | Validation distante avec biométrie | P2 | V1 | Mobile & remote | ⬜ Planned |
| 197 | Pairing QR et clés cryptographiques par appareil | P2 | V1 | Security | ⬜ Planned |
| 198 | Révocation appareil / Lost Phone mode | P2 | V1 | Security | ⬜ Planned |
| 199 | Remote Desktop capture écran | P2 | V1 | Mobile & remote | ⬜ Planned |
| 200 | Remote Desktop encodage adaptatif | P2 | V1 | Mobile & remote | ⬜ Planned |
| 201 | Remote Desktop input tactile / clavier / souris | P2 | V1 | Mobile & remote | ⬜ Planned |
| 202 | Remote multi-écrans | P2 | V1 | Mobile & remote | ⬜ Planned |
| 203 | Remote clipboard permissionné | P2 | V1 | Mobile & remote | ⬜ Planned |
| 204 | Remote file transfer | P2 | V1 | Mobile & remote | ⬜ Planned |
| 205 | Remote terminal restreint | P2 | V1 | Mobile & remote | ⬜ Planned |
| 206 | Remote reconnexion / changement Wi-Fi 4G | P2 | V1 | Mobile & remote | ⬜ Planned |
| 207 | STUN / TURN / P2P / Relay | P2 | V1 | Mobile & remote | ⬜ Planned |
| 208 | E2EE remote et authentification mutuelle | P2 | V1 | Security | ⬜ Planned |
| 209 | Anti-replay commandes distantes | P2 | V1 | Security | ⬜ Planned |
| 210 | Capability tokens remote à courte durée | P2 | V1 | Security | ⬜ Planned |
| 211 | Commandes distantes expirables / offline queue | P2 | V1 | Security | ⬜ Planned |
| 212 | Mode faible débit / UI sémantique remote | P2 | V1 | Mobile & remote | ⬜ Planned |
| 213 | Wake-on-LAN local | P2 | V1 | Mobile & remote | ⬜ Planned |
| 214 | Wake-on-LAN Internet via AUREN Bridge | P2 | V1 | Mobile & remote | ⬜ Planned |
| 215 | Diagnostic compatibilité Wake-on-LAN | P2 | V1 | Mobile & remote | ⬜ Planned |
| 216 | Contrôle écran DDC/CI | P2 | V1 | Mobile & remote | ⬜ Planned |
| 217 | Away Mode / retour présence / briefing après absence | P2 | V1 | Mobile & remote | ⬜ Planned |
| 218 | Phone as trusted authenticator | P2 | V1 | Security | ⬜ Planned |
| 219 | Phone as microphone | P2 | V1 | Mobile & remote | ⬜ Planned |
| 220 | Phone camera to PC | P2 | V1 | Mobile & remote | ⬜ Planned |
| 221 | Background iOS/Android + push notifications | P2 | V1 | Mobile & remote | ⬜ Planned |
| 222 | Offline Emergency Assistant | P2 | V1 | Mobile & remote | ⬜ Planned |
| 223 | Network Isolation Mode | P2 | V1 | Security | ⬜ Planned |
| 224 | Profile Export / Import chiffré | P2 | V1 | Memory | ⬜ Planned |
| 225 | Cross-PC migration | P2 | V1 | Memory | ⬜ Planned |
| 226 | Sync multi-device et conflict resolution | P2 | V1 | Mobile & remote | ⬜ Planned |
| 227 | Plugin Registry local et manifests signés | P3 | V1 avancée | Plugins & models | ✅ Done |
| 228 | Sandbox plugins et permissions par capability | P3 | V1 avancée | Security | ⬜ Planned |
| 229 | Plugin crash isolation et auto-disable | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 230 | Plugin compatibility test après update | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 231 | Plugin generator pour application inconnue | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 232 | Teach UI via accessibility tree + vision | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 233 | AUREN Small Models : intent/router/reranker | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 234 | AUREN Adapter LoRA/QLoRA | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 235 | Personal Distillation contrôlée | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 236 | Learning Queue pour corrections utiles | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 237 | Model Cards internes | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 238 | Benchmark modèles / hallucinations / tool success | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 239 | Model canary et rollback | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 240 | Predictive model preload | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 241 | Dynamic model eviction RAM/VRAM | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 242 | AUREN Engine Manager | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 243 | Foundation Model AUREN - R&D conditionnelle | P3 | V1 avancée | Plugins & models | ⬜ Planned |
| 244 | Personnalité adaptative | P3 | V1 avancée | Agents | ⬜ Planned |
| 245 | Initiative adaptative et Progressive Autonomy | P3 | V1 avancée | Agents | ⬜ Planned |
| 246 | Mini AUREN / Ambient / Dynamic Island desktop | P3 | V1 avancée | UX | ⬜ Planned |
| 247 | AUREN Labs et feature flags | P3 | V1 avancée | UX | ⬜ Planned |
| 248 | Configuration versioning et golden config | P3 | V1 avancée | Core | ✅ Done |
| 249 | Automatic update rollback local | P3 | V1 avancée | Core | ⬜ Planned |
| 250 | Honey Secret Detection | P3 | V1 avancée | Security | ⬜ Planned |
| 251 | Exfiltration anomaly detector | P3 | V1 avancée | Security | ⬜ Planned |
| 252 | Secure Attention Confirmation | P3 | V1 avancée | Security | ⬜ Planned |
| 253 | Compte public et identité utilisateur | — | V2 | V2 | ⬜ Planned |
| 254 | Passkeys / WebAuthn | — | V2 | Security | ⬜ Planned |
| 255 | MFA et step-up authentication | — | V2 | Security | ⬜ Planned |
| 256 | Recovery codes et récupération anti-social-engineering | — | V2 | Security | ⬜ Planned |
| 257 | Session list / révocation / global logout | — | V2 | Security | ⬜ Planned |
| 258 | Anti credential stuffing / rate limits / enumeration | — | V2 | Security | ⬜ Planned |
| 259 | Device Service et trust par appareil | — | V2 | V2 | ⬜ Planned |
| 260 | Backend multi-tenant local-first | — | V2 | V2 | ⬜ Planned |
| 261 | Isolation tenant anti-IDOR/BOLA | — | V2 | Security | ⬜ Planned |
| 262 | Secrets cloud via KMS/HSM/Vault | — | V2 | Security | ⬜ Planned |
| 263 | Installer Windows public | — | V2 | V2 | ⬜ Planned |
| 264 | Code signing et réputation SmartScreen | — | V2 | Security | ⬜ Planned |
| 265 | Auto-update signé / anti-downgrade / canary | — | V2 | Security | ⬜ Planned |
| 266 | Compromission clé de signature : rotation d’urgence | — | V2 | Security | ⬜ Planned |
| 267 | Remote Relay à l’échelle | — | V2 | V2 | ⬜ Planned |
| 268 | Relays aveugles E2EE | — | V2 | Security | ⬜ Planned |
| 269 | Anti-DDoS / quotas relay | — | V2 | Security | ⬜ Planned |
| 270 | Support client privacy-by-default | — | V2 | V2 | ⬜ Planned |
| 271 | Recovery compte grand public sans backdoor PC | — | V2 | Security | ⬜ Planned |
| 272 | AI Gateway multi-provider | — | V2 | V2 | ⬜ Planned |
| 273 | Quotas / crédits / fair-use | — | V2 | V2 | ⬜ Planned |
| 274 | Optimisation marge LLM/STT/TTS | — | V2 | V2 | ⬜ Planned |
| 275 | Abonnements Stripe | — | V2 | V2 | ⬜ Planned |
| 276 | Entitlements et états abonnement | — | V2 | V2 | ⬜ Planned |
| 277 | Taxes / TVA / facturation | — | V2 | V2 | ⬜ Planned |
| 278 | Télémétrie produit privacy-safe | — | V2 | V2 | ⬜ Planned |
| 279 | Founder / product analytics | — | V2 | V2 | ⬜ Planned |
| 280 | Admin Portal sécurisé JIT/JEA | — | V2 | Security | ⬜ Planned |
| 281 | RGPD privacy by design | — | V2 | V2 | ⬜ Planned |
| 282 | Droits accès/export/rectification/suppression | — | V2 | V2 | ⬜ Planned |
| 283 | DPIA / traitement à risque | — | V2 | V2 | ⬜ Planned |
| 284 | ePrivacy cookies / SDK consent | — | V2 | V2 | ⬜ Planned |
| 285 | AI Act classification et transparence | — | V2 | V2 | ⬜ Planned |
| 286 | Cyber Resilience Act / SBOM / vulnérabilités | — | V2 | V2 | ⬜ Planned |
| 287 | Consumer law / retrait / annulation / quotas clairs | — | V2 | V2 | ⬜ Planned |
| 288 | Accessibilité WCAG 2.2 AA / EAA | — | V2 | V2 | ⬜ Planned |
| 289 | Anti-abus Remote / consentement propriétaire machine | — | V2 | Security | ⬜ Planned |
| 290 | Indicateur remote non masquable | — | V2 | Security | ⬜ Planned |
| 291 | Audit installation silencieuse anormale | — | V2 | Security | ⬜ Planned |
| 292 | Data residency / EU-only option | — | V2 | V2 | ⬜ Planned |
| 293 | Multi-région et continuité cloud | — | V2 | V2 | ⬜ Planned |
| 294 | SLO / RTO / RPO V2 | — | V2 | V2 | ⬜ Planned |
| 295 | Suppression différée dans backups immuables | — | V2 | V2 | ⬜ Planned |
| 296 | Crash reporting redacted | — | V2 | V2 | ⬜ Planned |
| 297 | Politique EDR / antivirus entreprise | — | V2 | Security | ⬜ Planned |
| 298 | Marketplace plugins | — | V2 | V2 | ⬜ Planned |
| 299 | SDK public | — | V2 | V2 | ⬜ Planned |
| 300 | Vérification développeurs / traders marketplace | — | V2 | Security | ⬜ Planned |
| 301 | Plugin kill switch global | — | V2 | Security | ✅ Done |
| 302 | Model / dependency kill switch global | — | V2 | Security | ✅ Done |
| 303 | Licences et provenance des modèles | — | V2 | V2 | ⬜ Planned |
| 304 | Dataset governance et consentement entraînement | — | V2 | V2 | ⬜ Planned |
| 305 | Politique mineurs / âge | — | V2 | V2 | ⬜ Planned |
| 306 | Plan de fin de service | — | V2 | V2 | ⬜ Planned |
| 307 | Portabilité complète et export final | — | V2 | V2 | ⬜ Planned |
| 308 | Platform Abstraction Contract | P0 | Multiplatform | Platform | ⬜ Planned |
| 309 | Windows Platform Adapter | P0 | Multiplatform | Platform | 🟡 Partial: native Windows integrations exist in Auren.Windows; the shared adapter contract (308) does not yet |
| 310 | macOS Platform Adapter | P1 | Multiplatform | Platform | ⬜ Planned |
| 311 | Linux Platform Adapter | P1 | Multiplatform | Platform | ⬜ Planned |
| 312 | Android Platform Adapter | P1 | Multiplatform | Platform | ⬜ Planned |
| 313 | iOS Platform Adapter | P1 | Multiplatform | Platform | ⬜ Planned |
| 314 | AUREN Node Identity | P0 | Multiplatform | Platform | ⬜ Planned |
| 315 | Capability Manifest | P0 | Multiplatform | Platform | ⬜ Planned |
| 316 | Device Registry | P0 | Multiplatform | Platform | ⬜ Planned |
| 317 | Device Capability & Delegation Engine | P0 | Multiplatform | Platform | ⬜ Planned |
| 318 | Cross-device Mission Routing | P1 | Multiplatform | Platform | ⬜ Planned |
| 319 | Cross-device Secure Transfer | P0 | Multiplatform | Platform | ⬜ Planned |
| 320 | Cross-device Context Resume | P1 | Multiplatform | Platform | ⬜ Planned |
| 321 | Dynamic Capability UI | P0 | Multiplatform | Platform | ⬜ Planned |
| 322 | Platform Support Matrix | P0 | Multiplatform | Platform | ✅ Done |
| 323 | Mobile-as-Compute-Node | P2 | Multiplatform | Platform | ⬜ Planned |
| 324 | Desktop-as-Compute-Node | P1 | Multiplatform | Platform | ⬜ Planned |
| 325 | Cross-platform Acceptance Harness | P0 | Multiplatform | Platform | ✅ Done |
| 326 | Platform Graceful Degradation | P0 | Multiplatform | Platform | ⬜ Planned |

## Additional requirements (N-001 to N-030)

Cross-cutting capabilities added in a later revision of the manual. None started yet.

| # | Capability | Priority | Scope | Nature |
|---|---|---|---|---|
| N-001 | Personality & Communication Engine | P1 | V1+V2 | Exigence normative |
| N-002 | Fast Command Engine | P0 | V1+V2 | Exigence normative |
| N-003 | Local Micro-Response Generator | P1 | V1+V2 | Exigence normative |
| N-004 | Cloud Necessity Predictor | P1 | V1+V2 | Exigence normative |
| N-005 | Personal Model Benchmark Router | P2 | V1+V2 | Exigence normative |
| N-006 | Fast Path Learning | P2 | V1 | Exigence normative |
| N-007 | Digital Twin Inventory | P1 | V1+V2 | Exigence normative |
| N-008 | Digital Twin Timeline & Drift | P1 | V1+V2 | Exigence normative |
| N-009 | Software Reputation & Threat Intelligence | P1 | V1+V2 | Exigence normative |
| N-010 | Quarantine & Safe Remediation | P1 | V1+V2 | Exigence normative |
| N-011 | Personal Attention Model | P2 | V1+V2 | Exigence normative |
| N-012 | Notification Firewall | P1 | V1+V2 | Exigence normative |
| N-013 | Smart Notification Digest | P2 | V1+V2 | Exigence normative |
| N-014 | Routine Evolution Engine | P2 | V1 | Exigence normative |
| N-015 | Routine Multi-objective Evaluator | P2 | V1 | Exigence normative |
| N-016 | Speaker Diarization | P1 | V1+V2 | Exigence normative |
| N-017 | Overlapping Speech Separation | P2 | V1+V2 | Exigence normative |
| N-018 | Bystander Privacy | P0 | V1+V2 | Exigence normative |
| N-019 | Guest Voice Mode | P2 | V1+V2 | Exigence normative |
| N-020 | Composable Context Modes | P1 | V1+V2 | Exigence normative |
| N-021 | Digital Emergency Mode | P1 | V1+V2 | Exigence normative |
| N-022 | Cloud Budget Controller | P1 | V1+V2 | Exigence normative |
| N-023 | International Language Context | V2-P0 | V2 | Exigence normative |
| N-024 | Code-switching Understanding | V2-P0 | V2 | Exigence normative |
| N-025 | Multilingual STT/TTS Router | V2-P0 | V2 | Exigence normative |
| N-026 | Language-specific Security Regression | V2-P0 | V2 | Exigence normative |
| N-027 | Per-speaker Language Preference | V2-P1 | V2 | Exigence normative |
| N-028 | International Formatting Layer | V2-P0 | V2 | Exigence normative |
| N-029 | Language Support Quality Gate | V2-P0 | V2 | Exigence normative |
| N-030 | Product Naming Consistency | P0 | V1+V2 | Exigence normative |
