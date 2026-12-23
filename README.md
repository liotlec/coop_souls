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

## Catalogue

L'onglet **Catalogue** cherche des mods sur Nexus Mods (Elden Ring, Dark Souls III et Armored Core VI) :

1. Cherche un nom, ou affiche les mods les plus téléchargés.
2. **Ajouter** ouvre la page du mod sur Nexus. Télécharge le fichier là-bas.
3. Le launcher repère le fichier dans Téléchargements et l'ajoute au modpack utilisé.

Le launcher ne télécharge aucun mod lui-même et ne demande ni compte ni clé. Il utilise l'[API publique de Nexus Mods](https://graphql.nexusmods.com/), seulement quand tu fais une recherche. Le contenu adulte est masqué. Un mod affiché n'est pas forcément compatible avec Seamless Co-op : lis sa page.

## Randomizer

L'onglet **Randomizer** mélange les objets et les ennemis, avec le même résultat pour tout le groupe :

1. **Télécharger le randomizer** ouvre sa page Nexus ; le launcher repère le zip et l'installe.
2. **Ouvrir le randomizer** : choisis tes options et clique sur *Randomize*. Le dossier du jeu est déjà rempli. Le launcher voit le mélange dès qu'il est fait.
3. **Copier le code** donne à tes amis la version exacte, la graine et les options. Ils le collent, puis refont le mélange de leur côté. Le launcher refuse de lancer un mélange différent.

| Jeu | Randomizer | Chargement |
|---|---|---|
| Elden Ring | [Item and Enemy Randomizer](https://www.nexusmods.com/eldenring/mods/428) | Mod Engine fourni avec lui |
| Dark Souls III | [Static Item and Enemy Randomizer](https://www.nexusmods.com/darksouls3/mods/361) | Mod Engine fourni avec lui, sans son correctif anti-plantage (incompatible avec Seamless Co-op) |
| Dark Souls II | [Dark Souls II Randomizer](https://www.nexusmods.com/darksouls2/mods/1317) | Depuis le dossier du jeu ; `dinput8.dll` n'y reste que pendant la partie |

Dark Souls Remastered et Armored Core VI n'ont pas de randomizer annoncé compatible avec Seamless Co-op. Les randomizers d'Elden Ring et de Dark Souls III demandent le runtime .NET de Microsoft (.NET 6 Desktop Runtime pour Dark Souls III) ; Windows le propose s'il manque.

## Où sont les fichiers

Dans `%LOCALAPPDATA%\SeamlessLauncher` :

- `reglages.json` : groupes et réglages. Les mots de passe y sont chiffrés par Windows pour ton compte.
- `Sauvegardes` : tes parties, copiées avant chaque installation (les 10 dernières par jeu).
- `Mods`, `Profils`, `me3` : les mods de tes modpacks et leur chargeur.
- `Randomizer` : les randomizers installés, et la version précédente dans `….ancien`.
- `Anciens mods` : les 2 dernières versions remplacées de chaque mod.

Le mod lit son mot de passe en clair dans son propre `.ini`. N'utilise pas un mot de passe personnel.

## Développer

SDK .NET 10 requis.

- Générer l'exe : `.\publier.ps1`
- Publier une version : mettre à jour `NOTES.md` et la version dans le `.csproj`, puis envoyer un tag `v…`. GitHub génère l'exe et le publie.
- Tester : `dotnet test tests\SeamlessLauncher.Tests`
- Essayer sans toucher aux vrais jeux : `SeamlessLauncher.exe --bac-a-sable C:\un\dossier`
- Ajouter un jeu : une entrée dans `src\SeamlessLauncher\Core\Games.cs`, son randomizer éventuel au même endroit, son métal dans `Palette.cs`, son médaillon et sa place dans la liste dans `Theme.xaml`, et son motif dans `illustrations/dessiner.py`.
- Redessiner les illustrations : `python illustrations/dessiner.py` (écrit `src/SeamlessLauncher/Art`).

## Composants tiers

- [SharpCompress](https://github.com/adamhathcock/sharpcompress) (MIT), pour lire les archives.
- [me3](https://github.com/garyttierney/me3) (Apache-2.0 / MIT), téléchargé depuis son dépôt officiel.
- Police [Marcellus](https://fonts.google.com/specimen/Marcellus) (SIL OFL 1.1, voir `Assets`).

Projet non officiel, sans lien avec FromSoftware, Bandai Namco Nexus Mods ni les auteurs de Seamless Co-op.
