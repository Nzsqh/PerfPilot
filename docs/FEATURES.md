# Fonctionnalités détaillées

Ce document décrit précisément ce que fait chaque module, **avec quelles API Windows**, et ses limites connues.
Principe général : une action n'est proposée que si elle repose sur une mesure ou un constat vérifiable.

## 1. Tableau de bord

| Mesure | Source |
|---|---|
| CPU | Compteur `\Processor Information(_Total)\% Processor Utility` (même valeur que le Gestionnaire des tâches), repli sur `% Processor Time`. |
| GPU | `\GPU Engine(*)\Utilization Percentage` : utilisation du moteur le plus sollicité (3D, copie, vidéo…), comme le Gestionnaire des tâches. |
| RAM | `GlobalMemoryStatusEx`. |
| Disques | `\PhysicalDisk(_Total)\% Idle Time` (activité = 100 − inactivité) et `Disk Bytes/sec`. |

Les compteurs sont ajoutés avec `PdhAddEnglishCounter` : ils fonctionnent quelle que soit la langue de Windows.
Le rafraîchissement (0,5 à 5 s) est réglable et **s'arrête** quand la fenêtre est réduite ou qu'une autre page est affichée.

## 2. Nettoyage

| Cible | Emplacement | Droits | Par défaut |
|---|---|---|---|
| Fichiers temporaires | `%TEMP%` (fichiers de plus de 24 h) | utilisateur | ✔ |
| Temp Windows | `C:\Windows\Temp` (plus de 24 h) | admin | ✔ |
| Rapports d'erreurs | `ProgramData\Microsoft\Windows\WER\{ReportArchive,ReportQueue,Temp}` et équivalents utilisateur | admin | ✔ |
| Vidages de plantage | `%LOCALAPPDATA%\CrashDumps\*.dmp` | utilisateur | ✔ |
| Journaux Windows | `Windows\Logs\{CBS,DISM,MoSetup,WindowsUpdate}\*.log/.cab/.etl` (plus de 7 jours) | admin | ✔ |
| Miniatures | `thumbcache_*.db` | utilisateur | ✔ |
| Cache Internet hérité | `INetCache\IE` | utilisateur | ✔ |
| Corbeille | API `SHQueryRecycleBin` / `SHEmptyRecycleBin` | utilisateur | ✔ (non coché dans « Optimiser ») |
| Caches navigateurs | `Cache_Data`, `Code Cache`, `GPUCache` (Chromium), `cache2` (Firefox), cache Opera | utilisateur | ✖ (sur demande) |
| Caches de shaders | `D3DSCache`, NVIDIA `DXCache`/`GLCache`, AMD `DxCache`/`DxcCache`/`GLCache`/`VkCache`, Intel `ShaderCache` | utilisateur | ✖ (sur demande + avertissement) |

Règles de sécurité appliquées à **chaque** fichier :
1. le chemin doit être strictement à l'intérieur de la racine prévue (`PathGuard`) ;
2. les liens symboliques et jonctions ne sont jamais suivis ;
3. un lecteur entier ou un dossier système majeur ne peut jamais être une racine ;
4. un fichier verrouillé (en cours d'utilisation) est ignoré, sans forcer ;
5. un navigateur ouvert bloque le nettoyage de son cache (revérifié juste avant la suppression) ;
6. cookies, historique, mots de passe et favoris ne sont jamais ciblés.

L'espace récupérable est calculé à l'analyse ; après le nettoyage, l'application affiche l'espace **réellement** libéré
et la variation mesurée de l'espace libre du disque système.

## 3. Processus

Pour chaque processus : nom, PID, éditeur (`FileVersionInfo`), **signature Authenticode** (`WinVerifyTrust`, y compris
les fichiers signés par catalogue Windows comme la plupart des binaires système, sans vérification de révocation en ligne),
CPU (temps processeur), RAM (mémoire privée), GPU (compteurs `GPU Engine` par PID), disque (`GetProcessIoCounters`),
utilité (description du fichier), impact (calculé sur les mesures réelles) et catégorie.

Ordre des règles de classification (`ProcessClassifier`) :

1. PerfPilot lui-même, processus noyau (PID 0/4, Registry, Memory Compression) → protégés.
2. Fichier inaccessible → protégé (impossible de vérifier son origine).
3. Antivirus / Microsoft Defender (dossier ou signataire) → système, protégé.
4. Anti-triche (Vanguard, EasyAntiCheat, BattlEye, FACEIT, EA AntiCheat…) : nom **et** éditeur attendus → protégé ; nom seul → **suspect**.
5. Composants de Windows (svchost, lsass, csrss…) : nom **et** dossier Windows **et** signature Microsoft → protégé ; sinon → **suspect**.
6. Tout binaire du dossier Windows signé Microsoft → protégé.
7. Processus hébergeant des services Windows (WMI `Win32_Service`) → protégé.
8. Pilotes et matériel (DriverStore, NVIDIA, AMD, Intel, Realtek, Dolby…) → protégé.
9. Launchers de jeux (Steam, Epic, Battle.net, Riot, EA, Ubisoft, GOG, Xbox…) : nom + éditeur → protégé.
10. Jeux (dossiers de bibliothèques de jeux ou profils de l'utilisateur) → protégé.
11. Parent d'un jeu/anti-triche en cours → protégé (dépendance).
12. Logiciels de périphériques (Logitech, Razer, Corsair…) → arrêt possible.
13. Utilitaires facultatifs connus (mises à jour Adobe/Google…) **avec signature vérifiée** → facultatif.
14. Processus de service (session 0) → non arrêtable depuis l'application.
15. Autres : signé → arrière-plan ; signature invalide → inconnu et suspect ; non signé → inconnu à vérifier.

Avant tout arrêt : confirmation détaillée, vérification que le PID n'a pas été réutilisé (heure de création), fermeture
propre (`CloseMainWindow`) puis arrêt forcé seulement si nécessaire. Le contrôleur refuse toujours un processus protégé.

## 4. Mémoire vive

Valeurs : totale, utilisée, disponible, en cache (veille + modifiée), en veille (`Standby Cache Core/Normal/Reserve Bytes`),
modifiée, libre (`Free & Zero Page List Bytes`), compressée (jeu de travail du processus *Memory Compression*), mémoire validée.

Le vidage de la liste de veille (`NtSetSystemInformation(SystemMemoryListInformation, MemoryPurgeStandbyList)`, droits
administrateur + privilège `SeProfileSingleProcessPrivilege`) n'est **jamais automatique**. Il n'est proposé que si la
mémoire libre est inférieure à 3 % et la liste de veille supérieure à 25 % de la RAM ; la mémoire libre est mesurée avant/après.

## 5. Mode Gaming

À l'activation (manuelle, ou automatique si un jeu est détecté) :
- mode d'alimentation : « Performances optimales » ou « Performances élevées » **s'ils existent** (aucun mode caché n'est créé) ;
- bannières de notification masquées (`HKCU\...\PushNotifications\ToastEnabled`, sauvegardé) ;
- mise en pause (`NtSuspendProcess`) ou fermeture propre des applications **choisies par l'utilisateur** dans le profil —
  les processus protégés et le jeu lui-même sont toujours ignorés.

L'état est enregistré sur disque **avant** les modifications. Restauration automatique quand le jeu se ferme, quand
l'utilisateur désactive le mode, quand PerfPilot est fermé, ou au prochain lancement après un plantage.
Le mode d'alimentation précédent n'est restauré que si l'utilisateur ne l'a pas changé entre-temps.

## 6. Démarrage

Sources : `Run` (HKCU, HKLM, HKLM WOW6432Node) et dossiers Démarrage (utilisateur, commun).
L'activation/désactivation écrit dans `Explorer\StartupApproved` — exactement comme le Gestionnaire des tâches — sans
supprimer l'entrée. L'ancienne valeur est sauvegardée et annulable.
L'impact affiché est le **retard mesuré par Windows** (événement 101 du journal *Diagnostics-Performance*), sinon « Non mesuré ».

## 7. Diagnostic

CPU, GPU (VRAM exacte via la clé du pilote), pilote graphique (version + date), RAM (quantité, fréquence configurée vs nominale,
nombre de barrettes), disques (`MSFT_PhysicalDisk` : type, santé ; usure et température via `MSFT_StorageReliabilityCounter`
en mode admin), volumes, températures accessibles (zones ACPI, `nvidia-smi` si présent), version exacte de Windows
(10/11 distingués par le numéro de build), mode d'alimentation, Mode Jeu de Windows, durée du dernier démarrage, uptime.

Recommandations (`RecommendationEngine`) : disque plein/presque plein, RAM insuffisante, XMP/EXPO probablement désactivé,
barrette unique, pilote graphique de plus d'un an, santé/usure disque, Windows sur HDD, uptime > 7 jours,
mode Économie d'énergie sur secteur, Mode Jeu désactivé, nombreux programmes au démarrage, GPU > 85 °C.

## 8. Sécurité, annulation et historique

- Point de restauration (`SystemRestore.CreateRestorePoint`) avant les actions sensibles, si activé et en mode admin.
  Si Windows refuse (limite d'un point par 24 h, protection désactivée), c'est indiqué honnêtement.
- Toute modification de registre passe par `RegistryBackup` (existence, type et valeur sauvegardés → restauration exacte).
- `UndoService` : liste persistante des modifications réversibles, annulables depuis l'Historique.
- `ActionHistory` : journal local (JSON lines) de toutes les actions.
- Manifeste `asInvoker` : élévation uniquement à la demande de l'utilisateur.

## Limites connues

- Les températures CPU précises nécessitent un pilote noyau tiers : PerfPilot n'en installe pas et n'affiche que ce que
  Windows expose de manière standard.
- L'impact au démarrage n'est connu que si Windows l'a mesuré (journal accessible en mode administrateur).
- Les tâches planifiées lancées à l'ouverture de session ne sont pas encore listées dans le module Démarrage.
