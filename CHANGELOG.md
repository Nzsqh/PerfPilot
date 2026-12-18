# Changelog

Toutes les modifications notables de ce projet sont documentées ici.
Le format suit [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/) et le projet respecte le [versionnage sémantique](https://semver.org/lang/fr/).

## [Unreleased]

## [1.0.0] - 2026-12-18

### Ajouté
- Tableau de bord temps réel (CPU, GPU, RAM, disques) avec graphiques de performances.
- « Optimiser mon PC » : analyse complète, actions adaptées à la configuration, résumé, confirmation des actions sensibles et mesures avant/après.
- Nettoyage : %TEMP%, Temp Windows, rapports d'erreurs, vidages de plantage, journaux Windows, miniatures, cache Internet hérité, corbeille, caches navigateurs (optionnel) et caches de shaders (optionnel, avec avertissement).
- Gestionnaire de processus : éditeur, signature Authenticode (intégrée ou catalogue), consommation CPU/RAM/GPU/disque, utilité, impact, six catégories, protections par défaut.
- Moniteur de mémoire détaillé (cache, veille, modifiée, compressée, validée) et vidage facultatif de la liste de veille.
- Mode Gaming : détection des jeux, profils par jeu, mode d'alimentation, notifications, mise en pause/fermeture d'applications choisies, restauration automatique (même après un plantage).
- Gestion du démarrage via les clés `StartupApproved`, retard mesuré par Windows, annulation.
- Diagnostic système et recommandations justifiées.
- Historique des actions et annulation des modifications réversibles ; point de restauration avant les modifications sensibles.
- Interface en français et en anglais, thème sombre.
- Exécutable autonome, version portable, installateur Inno Setup, CI GitHub Actions et publication automatique des releases.

[Unreleased]: ../../compare/v1.0.0...HEAD
[1.0.0]: ../../releases/tag/v1.0.0
