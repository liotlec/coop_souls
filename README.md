# Seamless Launcher

Installe, met à jour et lance les mods Seamless Co-op, avec un mot de passe par groupe d'amis.

**[Télécharger la dernière version](https://github.com/liotlec/coop_souls/releases)** (version de test, pas encore essayée avec les vrais jeux)

| Jeu | Installation |
|---|---|
| Elden Ring, Dark Souls II (Scholar of the First Sin), Armored Core VI | Automatique, depuis le GitHub de l'auteur du mod (empreinte SHA-256 vérifiée) |
| Dark Souls III, Dark Souls Remastered | La page Nexus s'ouvre, tu télécharges le zip, le launcher le repère et l'installe |

Armored Core VI n'utilise pas de mot de passe : les joueurs se rejoignent par le menu MULTIPLAYER du jeu.

Nightreign n'est volontairement pas pris en charge : c'est déjà un jeu multijoueur.

## Mods et modpacks

Chaque jeu a un onglet **Mods** (Elden Ring, Dark Souls III et Armored Core VI) :

1. Crée un modpack et ajoute les fichiers `.zip`, `.7z` ou `.rar` téléchargés sur Nexus.
2. **Copier le code** donne un texte à envoyer à tes amis.
3. Ils le collent dans **Code reçu d'un ami**. Le launcher ouvre la page Nexus de chaque mod manquant, reconnaît le bon fichier dans Téléchargements et l'installe.

Le code contient la liste des mods (nom, page Nexus, empreinte du fichier, ordre). Il ne contient ni les fichiers, qui appartiennent à leurs auteurs, ni le mot de passe. Les réglages de Seamless Co-op ne sont pas partagés non plus.

Les mods sont chargés par [me3](https://github.com/garyttierney/me3), téléchargé et vérifié au premier lancement avec mods. Le dossier du jeu n'est pas modifié par les mods. me3 ne gère pas Dark Souls II ni Dark Souls Remastered : l'onglet l'indique pour ces jeux. Les mods qui apportent leur propre chargeur (`dinput8.dll`, etc.) sont refusés.

Un mod peut contenir un programme (DLL) : n'accepte que les codes de personnes en qui tu as confiance.

## Où sont les fichiers

Dans `%LOCALAPPDATA%\SeamlessLauncher` :

- `reglages.json` : groupes et réglages. Les mots de passe y sont chiffrés par Windows pour ton compte.
- `Sauvegardes` : tes parties, copiées avant chaque installation (les 10 dernières par jeu).
- `Mods`, `Profils`, `me3` : les mods de tes modpacks et leur chargeur.
- `Anciens mods` : les 2 dernières versions remplacées de chaque mod.

Le mod lit son mot de passe en clair dans son propre `.ini`. N'utilise pas un mot de passe personnel.

## Développer

SDK .NET 10 requis.

- Générer l'exe : `.\publier.ps1`
- Publier une version : mettre à jour `NOTES.md` et la version dans le `.csproj`, puis envoyer un tag `v…`. GitHub génère l'exe et le publie.
- Tester : `dotnet test tests\SeamlessLauncher.Tests`
- Essayer sans toucher aux vrais jeux : `SeamlessLauncher.exe --bac-a-sable C:\un\dossier`
- Ajouter un jeu : une entrée dans `src\SeamlessLauncher\Core\Games.cs`, et son illustration dans `MainWindow.xaml`.

## Composants tiers

- [SharpCompress](https://github.com/adamhathcock/sharpcompress) (MIT), pour lire les archives.
- [me3](https://github.com/garyttierney/me3) (Apache-2.0 / MIT), téléchargé depuis son dépôt officiel.
- Police [Marcellus](https://fonts.google.com/specimen/Marcellus) (SIL OFL 1.1, voir `Assets`).

Projet non officiel, sans lien avec FromSoftware, Bandai Namco ni les auteurs de Seamless Co-op.
