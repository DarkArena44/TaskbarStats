<div align="center">

<img src="installer/mac/icon.png" width="96" alt="">

# TaskbarStats

**Processeur, RAM, disque, réseau et carte graphique en direct,<br>dans la barre des tâches de Windows et la barre des menus du Mac.**

[![Version](https://img.shields.io/github/v/release/DarkArena44/TaskbarStats?label=version&color=3F8FF7)](https://github.com/DarkArena44/TaskbarStats/releases/latest)
[![Tests](https://img.shields.io/github/actions/workflow/status/DarkArena44/TaskbarStats/build.yml?branch=main&label=tests)](https://github.com/DarkArena44/TaskbarStats/actions/workflows/build.yml)
[![Licence MIT](https://img.shields.io/badge/licence-MIT-2C2C2C)](LICENSE)

<a href="https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe"><img src="docs/download-windows.svg" height="64" alt="Télécharger pour Windows 10 et 11"></a>
&nbsp;
<a href="https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg"><img src="docs/download-mac.svg" height="64" alt="Télécharger pour Mac (puce Apple)"></a>

<br>

<img src="docs/Windows.png" width="880" alt="TaskbarStats dans la barre des tâches de Windows, avec le panneau de la carte graphique ouvert">

</div>

## Fonctionnalités

Un clic sur une valeur ouvre son panneau, avec le nom du composant, sa charge et son historique.

- **Apps les plus gourmandes**, sur une seule ligne par logiciel, avec une croix pour les fermer.
- **Nettoyage de la RAM** en un clic, sans fermer les logiciels ouverts.
- **Santé du disque** : température, usure, total des données lues et écrites.
- **Réseau** : débits, latence, coupures et adresses IP.
- **Mise à jour intégrée** avec le bouton « MAJ », qui garde les réglages.

<table>
<tr>
<td align="center" valign="top" width="20%"><b>Processeur</b><br><br><img src="docs/Cpu.png" alt="Panneau Processeur"></td>
<td align="center" valign="top" width="20%"><b>RAM</b><br><br><img src="docs/Ram.png" alt="Panneau RAM, avec le bouton pour nettoyer et la croix pour fermer une app"></td>
<td align="center" valign="top" width="20%"><b>Disque</b><br><br><img src="docs/Disk.png" alt="Panneau Disque"></td>
<td align="center" valign="top" width="20%"><b>Réseau</b><br><br><img src="docs/Net.png" alt="Panneau Réseau"></td>
<td align="center" valign="top" width="20%"><b>GPU</b><br><br><img src="docs/Gpu.png" alt="Panneau GPU"></td>
</tr>
</table>

<div align="center">
<br>
<img src="docs/Mac.png" width="880" alt="TaskbarStats dans la barre des menus d'un Mac, avec le panneau RAM ouvert">
</div>

## Performances

| Panneaux fermés | Windows | Mac M1 |
|---|---|---|
| **Mémoire** | 12 Mo | 15 Mo |
| **Processeur** | moins de 0,5 % d'un cœur | moins de 0,5 % d'un cœur |
| **Téléchargement** | 3,8 Mo | 5,5 Mo |

## Installation

| | Windows | macOS |
|---|---|---|
| **Configuration** | Windows 10 ou 11, 64 bits | macOS 14 ou plus récent, puce Apple (M1 et suivantes) |
| **Installer** | Ouvrir [`TaskbarStats-Setup.exe`](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe) et suivre les étapes | Ouvrir [`TaskbarStats-macOS.dmg`](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg) et glisser l'app dans Applications |
| **Si le système bloque l'ouverture** | « Informations complémentaires », puis « Exécuter quand même » | Réglages Système > Confidentialité et sécurité, puis « Ouvrir quand même » |
| **Désinstaller** | Paramètres > Applications | Décocher « Lancer au démarrage », quitter l'app, puis la mettre à la corbeille |

Un clic droit sur les valeurs permet de quitter l'app et de choisir si elle se lance au démarrage.

## Confidentialité

Aucune donnée n'est collectée. L'app contacte seulement Cloudflare, pour mesurer la latence et afficher l'adresse IP publique, et GitHub pour les mises à jour.

## Compilation

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download) et les outils C++ de Visual Studio (Windows) ou de Xcode (Mac). Les fichiers sont créés dans `dist`.

- **Windows** : installer [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 ou plus récent, puis lancer `build.ps1`.
- **macOS** : `pip3 install dmgbuild==1.6.5`, puis `./build-mac.sh`.

---

<div align="center">
<sub>

[Nouveautés](CHANGELOG.md) · [Toutes les versions](https://github.com/DarkArena44/TaskbarStats/releases) · [Signaler un problème](https://github.com/DarkArena44/TaskbarStats/issues) · [Licence MIT](LICENSE)

Inspiré de [Stats](https://github.com/exelban/stats) pour macOS. Les captures montrent des valeurs d'exemple.

</sub>
</div>
