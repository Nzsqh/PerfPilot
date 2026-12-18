# Publier une nouvelle version

La publication est entièrement automatisée par GitHub Actions (`.github/workflows/release.yml`).

## Procédure

1. **Mettre à jour la version** dans `Directory.Build.props` :
   ```xml
   <Version>1.1.0</Version>
   ```
2. **Compléter `CHANGELOG.md`** : renommer la section `[Unreleased]` en `[1.1.0] - AAAA-MM-JJ` et en recréer une vide.
   Le contenu de cette section devient automatiquement le texte de la release.
3. **Vérifier localement** (facultatif mais recommandé) :
   ```powershell
   ./scripts/publish.ps1
   ```
4. **Commit, tag et push** :
   ```powershell
   git add -A
   git commit -m "Version 1.1.0"
   git tag v1.1.0
   git push origin main --tags
   ```

GitHub Actions va alors : compiler, lancer les tests, produire l'exécutable autonome, la version portable,
l'installateur et `SHA256SUMS.txt`, puis créer la release `v1.1.0` avec ces fichiers.

Un tag contenant un tiret (ex. `v1.2.0-beta.1`) crée une **pré-version**.

## Versionnage

[Versionnage sémantique](https://semver.org/lang/fr/) : `MAJEUR.MINEUR.CORRECTIF`.
- CORRECTIF : corrections sans changement de comportement.
- MINEUR : nouvelles fonctionnalités compatibles.
- MAJEUR : changements incompatibles (format des données locales, etc.).

## En cas d'échec

- Onglet **Actions** du dépôt → ouvrir l'exécution en échec → étape concernée.
- Supprimer le tag fautif si nécessaire, corriger, puis recréer le tag :
  ```powershell
  git tag -d v1.1.0
  git push origin :refs/tags/v1.1.0
  ```

## Signature de code (optionnel)

Les exécutables ne sont pas signés par défaut (SmartScreen peut avertir). Pour les signer, ajouter un certificat
de signature de code dans les secrets du dépôt et une étape `signtool sign` avant la création de la release.
