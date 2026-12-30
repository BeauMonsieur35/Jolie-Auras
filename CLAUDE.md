# JolieAuras : contexte du projet

## Le projet
Plugin Dalamud (FFXIV) nommé **JolieAuras** : un suivi de recharges, buffs (sur soi) et debuffs (sur la cible) à la WeakAuras / ElvUI.
- Icônes dans des groupes aimantés, au style de la barre d'action du jeu.
- Multi-jobs, avec des profils par personnage.
- Commandes en jeu : `/jolieauras` et `/ja`.
- Dépôt GitHub public : https://github.com/BeauMonsieur35/Jolie-Auras (compte BeauMonsieur35).
- Dépôt de plugins personnalisé : `https://raw.githubusercontent.com/BeauMonsieur35/Jolie-Auras/main/repo.json`

## Techno
- Dalamud API 15, Dalamud.NET.Sdk 15.0.0, .NET 10, ImGui (Dalamud.Bindings.ImGui), FFXIVClientStructs, Lumina.
- Compilation : `dotnet build -c Release` dans ce dossier.
- Fichiers principaux : `Plugin.cs`, `Overlay.cs` (affichage), `SettingsWindow.cs` (fenêtre de réglages), `GameData.cs` (données du jeu, lignées d'actions améliorées, lecture des recharges), `Config.cs`, `Fonts.cs`, `GrayIcons.cs`, `Hotbars.cs`.

## Règles de travail avec l'utilisatrice
- Réponses **courtes, simples, en français**, étape par étape.
- Ne modifie ou n'envoie rien sans qu'elle ait dit « applique » ou demandé clairement l'action. En cas de doute, propose d'abord.
- Elle teste en jeu et envoie des captures d'écran. Ne dis pas qu'une fonction marche tant qu'elle ne l'a pas confirmé.
- Quand elle doit taper des commandes elle-même, donne-les **une à la fois** (plusieurs collées ensemble se mélangent).
- Le nom affiché est « Jolie-Auras » (avec tiret et S), partout. Le nom interne (`InternalName`, dll, espace de noms, zip) reste `JolieAuras` : le changer couperait les mises à jour et perdrait les réglages.

## Publier une version
1. Compiler : `dotnet build -c Release` (s'arrêter à la moindre erreur).
2. `git pull --no-edit` (le robot GitHub met à jour `repo.json`).
3. `git add .`, `git commit -m "<description>"`, `git push`.
4. Pour publier : `git tag vX.Y.Z` puis `git push origin vX.Y.Z`. GitHub Actions compile, crée la release et met à jour `repo.json` (3 à 5 minutes).
- `Publier.bat` fait tout cela en posant deux questions. `Publier-auto.bat` publie sans questions (il faut y modifier le message et la version).
- Dernière version publiée : v0.17.2.
- `repo.json` doit rester un **tableau JSON** (`[ ... ]`), jamais un objet seul.
- Le workflow est dans `.github/workflows/release.yml`. Il télécharge Dalamud avant de compiler.
- L'icône du plugin est dans `images/icon.png` (incluse dans le zip) et `icon.png` (pour `repo.json`).

## Comportements à connaître
- **Lignées d'actions** : `GameData.EnsureLineage` regroupe les versions améliorées d'une même action, grâce à `GetAdjustedActionId`, à `IsUpgrade`, au nom avec chiffre romain, et au tableau `KnownUpgrades`. Ce tableau a été écrit de mémoire : s'il manque une paire d'actions, l'ajouter.
- **Entrées** : Visibilité (Toujours, Si actif, Si inactif, Si utilisable), Suivre le combo, Remplacement automatique du jeu (`NoAuto`), Action de remplacement (`Alternate`, affichée dès qu'elle est utilisable).
- **Info-bulle** : celle de JolieAuras (ImGui, `Overlay.Tooltip` et `TooltipText.cs` pour les couleurs des termes). Plus d'info-bulle du jeu ni de cadre déplaçable.
- **Polices** : vraies polices ImGui de taille réelle (19 pour les réglages, 21 pour le sélecteur), jamais `SetWindowFontScale` (texte flou).
- Au premier lancement, la config des anciens noms (`JolieAura`, `PistoAuras`) est importée.

## À vérifier en jeu (non confirmé)
Texte « Tout » sur Brasier et Désespoir, Suppuration avec `NoAuto`, comportement des Atouts, option d'alignement, visibilité « Si utilisable », correction du clignotement des onglets Profils et Options, icône dans l'installateur.
