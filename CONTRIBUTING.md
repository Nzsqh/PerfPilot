# Contribuer à PerfPilot

Merci de votre intérêt ! Quelques règles simples :

1. **Pas de pseudo-optimisation** : toute nouvelle action doit apporter un bénéfice mesurable et documenté.
   Les « tweaks » de registre non documentés, la désactivation de services de sécurité ou de mises à jour seront refusés.
2. **Réversible par défaut** : toute modification d'état doit être sauvegardée (`RegistryBackup`, `UndoService`) et historisée.
3. **Testé** : la logique de décision doit être couverte par des tests dans `tests/PerfPilot.Core.Tests`.
4. **Traduit** : chaque texte visible passe par une clé de traduction (`tools/i18n_*.py` puis `python tools/gen_i18n.py`).

## Développement

```powershell
dotnet build PerfPilot.sln
dotnet test PerfPilot.sln
dotnet run --project src/PerfPilot.App
```

Style : `.editorconfig` du dépôt, C# moderne (espaces de noms de fichier, `Nullable` activé).

## Pull requests

- Une PR = un sujet.
- Décrivez le comportement avant/après et comment vous l'avez vérifié.
- La CI (compilation + tests) doit être verte.
