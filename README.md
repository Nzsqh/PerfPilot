<p align="center">
  <img src="src/PerfPilot.App/Assets/logo.png" width="96" alt="PerfPilot" />
</p>

<h1 align="center">PerfPilot</h1>

<p align="center">
  Outil open source pour garder un PC gamer Windows 10/11 propre et réactif, sans tweaks douteux.<br/>
  <a href="#english">English below</a>
</p>

<p align="center">
  <a href="../../actions/workflows/ci.yml"><img src="../../actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
</p>

## Pourquoi

La plupart des « boosters » promettent des FPS en plus, coupent des protections de Windows ou appliquent des clés de registre dont personne ne connaît l'effet. PerfPilot essaie de faire l'inverse : il montre des mesures avant/après plutôt que des gains supposés, ne touche jamais à Defender, au pare-feu ni à Windows Update, sauvegarde tout ce qu'il modifie pour pouvoir l'annuler, et ne se connecte pas à Internet.

## Ce qu'il fait

- Tableau de bord CPU, GPU, RAM et disques en temps réel (compteurs de performances Windows).
- « Optimiser mon PC » : analyse, propose seulement ce qui sert sur ta config, demande confirmation, puis affiche l'avant/après.
- Nettoyage des fichiers temporaires, rapports d'erreurs, journaux, miniatures, corbeille, et en option des caches navigateurs et de shaders. Les fichiers ouverts sont ignorés.
- Gestionnaire de processus avec éditeur, signature, consommation et catégorie. Windows, les pilotes, les antivirus, les launchers et les anti-triche sont protégés par défaut.
- Détail de la RAM, avec vidage de la liste de veille seulement quand ça a un intérêt.
- Mode Gaming (manuel ou automatique, profils par jeu) qui remet tout en place quand le jeu se ferme.
- Programmes au démarrage avec le retard mesuré par Windows, via le même mécanisme que le Gestionnaire des tâches.
- Diagnostic matériel et logiciel, et historique de toutes les actions avec annulation.

Interface en français et en anglais, thème sombre.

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
git clone https://github.com/Nzsqh/PerfPilot.git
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

Les PR sont bienvenues tant qu'elles restent dans l'esprit du projet : une action doit avoir un effet mesurable, être réversible (`RegistryBackup` / `UndoService`) et sa logique doit être testée dans `tests/PerfPilot.Core.Tests`. Les textes visibles passent par les fichiers `tools/i18n_*.py` puis `python tools/gen_i18n.py`. Pour ajouter une langue, copiez `src/PerfPilot.Core/Localization/en.json` et déclarez-le dans le `.csproj`.

Pour une faille de sécurité, utilisez plutôt le signalement privé de GitHub (onglet Security) qu'une issue publique.

## Licence

[MIT](LICENSE)

---

<a id="english"></a>
## English

PerfPilot is an open-source tool (C# / .NET 10, WPF) to keep a Windows 10/11 gaming PC clean and responsive without the usual snake-oil tweaks. It shows measured before/after numbers, never disables Defender, the firewall or Windows Update, backs up everything it changes so it can be undone, and doesn't go online.

It has a live dashboard, a one-click "Optimize my PC" with confirmation, a cleaner, a process manager that protects drivers, antivirus, launchers and anti-cheats by default (and never judges a process by its name alone), a RAM view, a Gaming Mode with per-game profiles, a startup manager using Windows' own `StartupApproved` mechanism, a diagnostics page and an action history with undo.

The UI is available in French and English (switchable at runtime). Installation and build steps are in the French sections above; the commands are the same.
