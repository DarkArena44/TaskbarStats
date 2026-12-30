<div align="center">

<img src="installer/mac/icon.png" width="96" alt="">

# TaskbarStats

**Ton processeur, ta RAM, ton disque, ton réseau et ta carte graphique, toujours sous les yeux.**<br>
Dans la barre des tâches de Windows et dans la barre des menus du Mac.

[![Dernière version](https://img.shields.io/github/v/release/DarkArena44/TaskbarStats?label=version&color=3F8FF7)](https://github.com/DarkArena44/TaskbarStats/releases/latest)
[![Tests](https://img.shields.io/github/actions/workflow/status/DarkArena44/TaskbarStats/build.yml?branch=main&label=tests)](https://github.com/DarkArena44/TaskbarStats/actions/workflows/build.yml)
![Windows et macOS](https://img.shields.io/badge/Windows%20%7C%20macOS-2C2C2C)
[![Licence MIT](https://img.shields.io/badge/licence-MIT-2C2C2C)](LICENSE)

<a href="https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe"><img src="docs/download-windows.svg" height="64" alt="Télécharger pour Windows 10 et 11"></a>
&nbsp;
<a href="https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg"><img src="docs/download-mac.svg" height="64" alt="Télécharger pour Mac (puce Apple)"></a>

<sub>Gratuit, léger et open source · [Mac avec processeur Intel](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS-Intel.dmg) · [Toutes les versions](https://github.com/DarkArena44/TaskbarStats/releases)</sub>

<br>

<img src="docs/Windows.png" width="880" alt="TaskbarStats dans la barre des tâches de Windows, avec le panneau de la carte graphique ouvert">

</div>

## Un clic, tous les détails

Clique sur une valeur pour ouvrir son panneau. Clique ailleurs pour le fermer.

<table>
<tr>
<td align="center" valign="top" width="20%"><b>Processeur</b><br><br><img src="docs/Cpu.png" alt="Panneau Processeur"></td>
<td align="center" valign="top" width="20%"><b>RAM</b><br><br><img src="docs/Ram.png" alt="Panneau RAM, avec la croix pour fermer une app"></td>
<td align="center" valign="top" width="20%"><b>Disque</b><br><br><img src="docs/Disk.png" alt="Panneau Disque"></td>
<td align="center" valign="top" width="20%"><b>Réseau</b><br><br><img src="docs/Net.png" alt="Panneau Réseau"></td>
<td align="center" valign="top" width="20%"><b>GPU</b><br><br><img src="docs/Gpu.png" alt="Panneau GPU"></td>
</tr>
</table>

- **Ton matériel :** chaque panneau donne le nom du composant, sa charge et son historique.
- **Les apps gourmandes :** tu vois lesquelles utilisent le processeur, la mémoire, le disque, le réseau ou la carte graphique.
- **Fin de tâche :** passe la souris sur une app et clique sur la croix pour la fermer.
- **La santé du disque :** température, usure et total des données lues et écrites.
- **La connexion :** débits, latence, coupures et adresses IP.
- **Les mises à jour :** le bouton « MAJ » installe la dernière version et garde tes réglages.

## Toute légère

L'app reste ouverte toute la journée, alors elle se fait oublier : une dizaine de Mo de mémoire et environ 1 % d'un seul cœur, ou moins. La version 1.8.0 a été réécrite de l'intérieur pour ça, sans changer son apparence.

| Au repos | Windows | Mac M1 |
|---|---|---|
| **Mémoire** | **12 Mo** <sub>(avant : 102 Mo)</sub> | **15 Mo** <sub>(avant : 132 Mo)</sub> |
| **Processeur** | **0,4 % d'un cœur** <sub>(avant : 3,9 %)</sub> | **1,1 % d'un cœur** <sub>(avant : 3,1 %)</sub> |
| **Téléchargement** | **3,7 Mo** <sub>(avant : 60 Mo)</sub> | **5,5 Mo** <sub>(avant : 42 Mo)</sub> |

<sub>Versions 1.7.0 et 1.8.0, mesurées pendant 30 à 60 secondes. Au repos : panneaux fermés ; pour la 1.7.0 sur Mac, l'app était en cours d'utilisation. Les valeurs changent un peu d'un ordinateur à l'autre.</sub>

## Aussi sur Mac

Les valeurs se placent en haut de chaque écran, au milieu ou juste à droite des menus. Sur un Mac à encoche, elles s'affichent dessous.

<div align="center">
<img src="docs/Mac.png" width="880" alt="TaskbarStats dans la barre des menus d'un Mac, avec un panneau ouvert">
</div>

## Installation

### Windows

<img src="docs/Setup.png" width="400" align="right" alt="La fenêtre d'installation">

1. Télécharge et ouvre [`TaskbarStats-Setup.exe`](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe).
2. Clique sur « Suivant », choisis le dossier, puis clique sur « Installer ».

Il faut Windows 10 ou 11 en 64 bits, sans droits administrateur.

> [!NOTE]
> Si Windows bloque l'ouverture, clique sur « Informations complémentaires », puis sur « Exécuter quand même ».

Pour désinstaller : Paramètres > Applications.

<br clear="right">

### macOS

1. Télécharge le fichier `.dmg` pour [puce Apple](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg) ou [processeur Intel](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS-Intel.dmg), et ouvre-le.
2. Glisse TaskbarStats dans Applications, puis ouvre l'app.

Il faut macOS 14 ou une version plus récente.

> [!NOTE]
> Le Mac bloque la première ouverture, car l'app n'est pas enregistrée chez Apple. Ferme le message, va dans Réglages Système > Confidentialité et sécurité, puis clique sur « Ouvrir quand même ».

Pour désinstaller : clic droit sur les valeurs, décoche « Lancer au démarrage », quitte l'app, puis mets-la à la corbeille.

## Questions fréquentes

<details>
<summary><b>Comment quitter l'app ou l'empêcher de démarrer avec l'ordinateur ?</b></summary>
<br>

Fais un clic droit sur les valeurs : le menu propose « Quitter » et le lancement au démarrage.
</details>

<details>
<summary><b>Pourquoi un tiret (–) à la place d'une valeur ?</b></summary>
<br>

Ton ordinateur ne donne pas cette information. C'est le cas du décodage vidéo sur macOS, par exemple.
</details>

<details>
<summary><b>Pourquoi un cadenas à la place de la croix ?</b></summary>
<br>

Le système a besoin de ce programme, ou il appartient à un autre utilisateur. TaskbarStats ne peut donc pas le fermer.

Avec la croix, l'app se ferme tout de suite, comme avec le gestionnaire des tâches : enregistre ton travail avant.
</details>

<details>
<summary><b>L'app envoie-t-elle mes données ?</b></summary>
<br>

Non. Elle contacte seulement Cloudflare, pour mesurer la latence et trouver ton adresse IP publique, et GitHub quand tu cliques sur « MAJ ».
</details>

<details>
<summary><b>Comment compiler l'app moi-même ?</b></summary>
<br>

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download), avec les outils C++ de Visual Studio sur Windows ou ceux de Xcode sur Mac.

- **Windows :** installe [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 ou plus récent, puis lance `build.ps1`.
- **macOS :** lance `pip3 install dmgbuild==1.6.5`, puis `./build-mac.sh` (ajoute `x64` pour un Mac Intel).

Les fichiers sont créés dans le dossier `dist`.
</details>

---

<div align="center">
<sub>

[Nouveautés](CHANGELOG.md) · [Signaler un problème](https://github.com/DarkArena44/TaskbarStats/issues) · [Licence MIT](LICENSE)

Inspiré de [Stats](https://github.com/exelban/stats) pour macOS. Les captures montrent des valeurs d'exemple.

</sub>
</div>
