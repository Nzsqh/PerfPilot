# Architecture

```
PerfPilot.sln
├── src/
│   ├── PerfPilot.Core/          Bibliothèque métier (aucune dépendance à WPF)
│   │   ├── Native/              P/Invoke (kernel32, ntdll, advapi32, shell32, powrprof, pdh)
│   │   ├── Monitoring/          SystemMonitor (CPU/GPU/RAM/disque), MemoryService, GpuCounterParser
│   │   ├── Cleaning/            CleanupCatalog, CleanupEngine, PathGuard, RecycleBinService
│   │   ├── Processes/           ProcessMonitor, ProcessClassifier, SignatureVerifier, ProcessController
│   │   ├── Startup/             StartupManager, StartupCommandParser
│   │   ├── Diagnostics/         DiagnosticsService (WMI/registre), RecommendationEngine
│   │   ├── Gaming/              GameModeService, GameProfile(Store), PowerPlanService, WindowsSettings
│   │   ├── Optimization/        OptimizationPlanner (analyse → plan → application → rapport)
│   │   ├── Safety/              ActionHistory, UndoService, RegistryBackup, RestorePointService
│   │   ├── Localization/        Localizer + fr.json / en.json (ressources intégrées)
│   │   ├── Settings/            AppSettings
│   │   └── Common/              AppPaths, JsonFile, ByteSize, AdminHelper
│   └── PerfPilot.App/           Application WPF (MVVM, CommunityToolkit.Mvvm)
│       ├── Themes/Dark.xaml     Thème sombre bleu/violet (styles de tous les contrôles)
│       ├── Controls/            SparklineChart (graphique léger dessiné en OnRender)
│       ├── Services/            AppServices (composition), Loc/TrExtension (traduction XAML), DialogService
│       ├── ViewModels/          Un ViewModel par page + MainViewModel (navigation)
│       └── Views/               Une vue (UserControl) par page + ConfirmDialog
├── tests/PerfPilot.Core.Tests   Tests unitaires xUnit
├── installer/PerfPilot.iss      Installateur Inno Setup
├── scripts/publish.ps1          Production des livrables
└── .github/workflows            CI (build + tests) et Release (tag → GitHub Release)
```

## Principes

- **Séparation stricte** : toute la logique et tous les appels système sont dans `PerfPilot.Core`, testable
  indépendamment de l'interface. L'application WPF ne fait qu'afficher et orchestrer.
- **Logique pure testable** : les décisions sensibles (classification des processus, garde-fous de chemins,
  pertinence du vidage mémoire, recommandations, interprétation des compteurs) sont des fonctions sans effet de bord.
- **Réversibilité par construction** : chaque modification d'état passe par `RegistryBackup` / `UndoService`,
  avec un `IUndoHandler` par type de modification (`registry-value`, `power-plan`).
- **Coût minimal** : chaque page est « activée » seulement quand elle est affichée (`ViewModelBase.Activate/Deactivate`) ;
  les minuteries s'arrêtent sinon. Une seule requête PDH par service ; les informations statiques des processus
  (chemin, signature) sont mises en cache par PID ; les signatures sont mises en cache par chemin + date.
- **Pas de dépendance réseau** : aucune bibliothèque ne contacte Internet ; la vérification de signature est faite
  sans contrôle de révocation en ligne.
- **Composition simple** : `AppServices` instancie chaque service une seule fois (pas de conteneur DI nécessaire).

## Flux « Optimiser mon PC »

```
Analyze()  ── scans de nettoyage, démarrage (retard mesuré), alimentation, Mode Jeu, mémoire, diagnostic
   │
   ▼
OptimizationPlan { Actions (cochables, sensibles/réversibles), conseils manuels, mesures "avant" }
   │   l'utilisateur coche, l'interface affiche le résumé → confirmation
   ▼
Apply()    ── point de restauration si action sensible → exécution → mesures "après"
   │
   ▼
OptimizationReport { avant, après, résultat de chaque action, état du point de restauration }
```

## Ajouter une fonctionnalité

1. Écrire le service dans `PerfPilot.Core` (logique pure séparée des appels système) + tests.
2. Toute modification persistante : sauvegarder l'état avec `RegistryBackup.Capture` ou un `IUndoHandler` dédié,
   puis `UndoService.Add` et `ActionHistory.Add`.
3. Ajouter les textes dans `tools/i18n_fr.py` et `tools/i18n_en.py`, puis `python tools/gen_i18n.py`
   (le test `AllLanguages_HaveTheSameKeys` vérifie la cohérence).
4. Créer le ViewModel (hérite de `ViewModelBase`) et la vue, puis l'enregistrer dans `MainViewModel` et `ViewTemplates.xaml`.
