<p align="center">
  <img src="src/PerfPilot.App/Assets/logo.png" width="96" alt="PerfPilot" />
</p>

<h1 align="center">PerfPilot</h1>

<p align="center">
  Optimiseur de performances <b>open source, honnête et sûr</b> pour PC gamers sous Windows 10 et 11.<br/>
  <i>Open-source, honest and safe performance optimizer for Windows 10/11 gaming PCs. — <a href="#english">English below</a></i>
</p>

<p align="center">
  <a href="../../actions/workflows/ci.yml"><img src="../../actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <img src="https://img.shields.io/badge/.NET-10%20LTS-512BD4" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 | 11" />
  <img src="https://img.shields.io/badge/licence-MIT-green" alt="MIT" />
</p>

---

## Pourquoi PerfPilot ?

La plupart des « boosters » promettent des gains de FPS imaginaires, désactivent des protections de Windows
ou appliquent des réglages de registre douteux. PerfPilot fait l'inverse :

- **Aucune promesse inventée** : l'application affiche des **mesures** (avant/après), jamais des gains de FPS supposés.
- **Sécurité d'abord** : Windows Defender, le pare-feu, Windows Update et les protections système ne sont **jamais** désactivés.
- **Tout est réversible** : chaque modification est sauvegardée, historisée et annulable ; point de restauration avant les changements sensibles.
- **Zéro télémétrie** : aucune connexion Internet, aucune collecte de données.
- **Léger** : les mesures sont suspendues quand la fenêtre est réduite ou que la page n'est pas affichée.

## Fonctionnalités

| Module | Ce qu'il fait |
|---|---|
| **Tableau de bord** | CPU, GPU, RAM et disques en temps réel avec graphiques (compteurs de performances Windows). |
| **Optimiser mon PC** | Analyse complète, propose uniquement les actions utiles à *votre* configuration, résumé + confirmation, mesures avant/après. |
| **Nettoyage** | `%TEMP%`, Temp Windows, rapports d'erreurs, journaux, miniatures, corbeille, caches navigateurs (sur demande) et caches de shaders (sur demande, avec avertissement). Espace récupérable affiché avant, espace réellement libéré après. Fichiers en cours d'utilisation ignorés. |
| **Processus** | Gestionnaire avancé : éditeur, signature numérique, CPU/RAM/GPU/disque, utilité, impact, catégorie. Protection par défaut des composants critiques (Windows, pilotes NVIDIA/AMD/Intel/audio, antivirus, launchers, anti-triche). |
| **Mémoire vive** | Totale, utilisée, disponible, en cache, en veille, modifiée, compressée. Vidage *facultatif* de la liste de veille, proposé seulement quand c'est pertinent, avec avantages/inconvénients expliqués. |
| **Mode Gaming** | Activation en un clic ou automatique : détection des jeux, mode d'alimentation performances, notifications masquées, mise en pause des applications choisies, **restauration automatique** à la fermeture du jeu. Profils par jeu. |
| **Démarrage** | Programmes lancés avec Windows, retard **mesuré par Windows**, activation/désactivation réversible (même mécanisme que le Gestionnaire des tâches). |
| **Diagnostic** | CPU, GPU, RAM (quantité/fréquence), températures accessibles, santé des SSD/HDD, espace disque, version de Windows, pilotes graphiques, uptime, recommandations justifiées. |
| **Historique** | Journal de toutes les actions + annulation des optimisations réversibles. |

L'interface est en **français** et en **anglais** (changement à chaud), avec un thème sombre bleu/violet.

Détails : [docs/FEATURES.md](docs/FEATURES.md) · Architecture : [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)

## Installation

Téléchargez la dernière version depuis la page [**Releases**](../../releases) :

| Fichier | Usage |
|---|---|
| `PerfPilot-x.y.z-setup-win-x64.exe` | Installateur Windows (installation par utilisateur ou pour tous). |
| `PerfPilot-x.y.z-win-x64.exe` | Exécutable autonome : un seul fichier, aucun .NET à installer. |
| `PerfPilot-x.y.z-portable-win-x64.zip` | Version portable : les données restent dans le dossier `data` à côté de l'exe. |
| `SHA256SUMS.txt` | Empreintes pour vérifier l'intégrité des fichiers. |

> PerfPilot démarre **sans** droits administrateur. Certaines fonctions (Temp Windows, liste de veille, point de restauration,
> programmes de démarrage « tous les utilisateurs », températures) les demandent : bouton *Relancer en administrateur*.

> L'exécutable n'est pas signé numériquement : Windows SmartScreen peut afficher un avertissement au premier lancement
> (« Informations complémentaires » → « Exécuter quand même »). Vérifiez l'empreinte SHA-256 si vous avez un doute.

## Compiler depuis les sources

Prérequis : Windows 10/11 et le **SDK .NET 10**.

```powershell
git clone https://github.com/<votre-compte>/PerfPilot.git
cd PerfPilot
dotnet build PerfPilot.sln -c Release
dotnet test PerfPilot.sln -c Release
dotnet run --project src/PerfPilot.App
```

Produire tous les livrables (exe autonome, portable, installateur si [Inno Setup 6](https://jrsoftware.org/isinfo.php) est installé) :

```powershell
./scripts/publish.ps1
```

## Ce que PerfPilot ne fera jamais

- Désactiver Windows Defender, le pare-feu, Windows Update, l'UAC ou toute autre protection.
- Modifier des clés de registre risquées ou non documentées.
- Appliquer des « tweaks » sans bénéfice mesurable (désactivation de services aléatoires, `Prefetch`, etc.).
- Arrêter un processus identifié uniquement par son nom.
- Envoyer la moindre donnée sur Internet.

## Confidentialité

Réglages, historique, sauvegardes d'annulation et profils de jeux sont stockés dans
`%LOCALAPPDATA%\PerfPilot` (ou `data\` en mode portable). Rien d'autre n'est écrit, rien n'est envoyé.

## Contribuer

Les contributions sont les bienvenues : voir [CONTRIBUTING.md](CONTRIBUTING.md) et [SECURITY.md](SECURITY.md).
Pour ajouter une langue, copiez `src/PerfPilot.Core/Localization/en.json` (mêmes clés) et déclarez-le dans le `.csproj`.

## Licence

[MIT](LICENSE)

---

<a id="english"></a>
## English

PerfPilot is a free, open-source performance optimizer for Windows 10/11 gaming PCs, built with C# / .NET 10 and WPF (MVVM).

- **Real-time dashboard** (CPU, GPU, RAM, disks) with charts.
- **One-click "Optimize my PC"**: full analysis, only relevant actions, summary + confirmation, measured before/after results.
- **Cleanup** of temp files, error reports, logs, thumbnails, Recycle Bin, browser caches and shader caches (opt-in), skipping files in use.
- **Smart process manager**: publisher, Authenticode signature, CPU/RAM/GPU/disk usage, purpose, impact and category. Critical components (Windows, GPU/audio drivers, antivirus, launchers, anti-cheat) are protected by default; a process is never judged by its name alone.
- **Memory monitor** with optional standby list purge (only suggested when it is actually relevant).
- **Gaming Mode** with per-game profiles and automatic restoration when the game exits.
- **Startup manager** using Windows' own `StartupApproved` mechanism, with impact measured by Windows itself.
- **Diagnostics** with evidence-based recommendations.
- **Safety**: restore point before sensitive changes, undo for reversible actions, local action history, admin rights requested only when needed, no telemetry, fully offline.

The UI is available in French and English (switchable at runtime). See the French sections above for installation and build instructions — commands are identical.
