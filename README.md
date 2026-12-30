# TaskbarStats

CPU, RAM, disque, réseau et GPU toujours sous les yeux : dans la barre des tâches de Windows, sur le panneau de Linux, sous la caméra du Mac.

<img src="docs/Bar.png" width="398" alt="La barre dans la barre des tâches">

<img src="docs/Cpu.png" width="160" alt="Panneau Processeur"> <img src="docs/Ram.png" width="160" alt="Panneau RAM"> <img src="docs/Disk.png" width="160" alt="Panneau Disque"> <img src="docs/Net.png" width="160" alt="Panneau Réseau"> <img src="docs/Gpu.png" width="160" alt="Panneau GPU">

## Télécharger

| Windows | macOS | Linux |
| :---: | :---: | :---: |
| **[Télécharger pour Windows](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe)** | **[Télécharger pour Mac (puce Apple)](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS.dmg)**<br>[Mac avec processeur Intel](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-macOS-Intel.dmg) | **[Télécharger pour Linux](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Linux.AppImage)** |
| Windows 10 ou 11, 64 bits | macOS 14 ou plus récent | 64 bits (x86-64) |

### Windows

1. Ouvre `TaskbarStats-Setup.exe`. Si Windows le bloque, clique sur « Informations complémentaires », puis « Exécuter quand même ».
2. Clique sur « Suivant », choisis le dossier, puis clique sur « Installer ». Aucun droit administrateur n'est demandé.

<img src="docs/Setup.png" width="596" alt="La fenêtre d'installation">

Pour désinstaller, va dans Paramètres > Applications.

### macOS

1. Ouvre le fichier `.dmg` et glisse TaskbarStats dans Applications.
2. Ouvre TaskbarStats depuis Applications. La première fois, le Mac la bloque, car l'app n'est pas enregistrée chez Apple : ferme le message, va dans Réglages Système > Confidentialité et sécurité, descends, puis clique sur « Ouvrir quand même ».

Les valeurs s'affichent en haut au milieu de chaque écran (un peu plus à droite sur un petit écran, pour laisser la place aux menus) : dans la barre des menus, ou juste sous l'encoche s'il y en a une. Quand une app en plein écran cache la barre des menus, elles reviennent avec elle dès que la souris touche le haut de l'écran.

<img src="docs/Mac.png" width="620" alt="La barre en haut de l'écran d'un Mac">

Pour désinstaller, fais un clic droit sur la barre, décoche « Lancer au démarrage », quitte l'app, puis mets-la à la corbeille.

### Linux

1. Rends le fichier exécutable : clic droit > Propriétés > autoriser l'exécution, ou `chmod +x TaskbarStats-Linux.AppImage`.
2. Ouvre-le. L'app se copie dans ton dossier personnel et s'ajoute au menu des applications : tu peux ensuite effacer le fichier téléchargé. Si rien ne s'ouvre, installe le paquet `fuse3`.

Les valeurs s'affichent sur le panneau du bas, ou en bas à gauche s'il n'y en a pas. Tu peux les déplacer avec la souris. Pour désinstaller, fais un clic droit sur la barre, puis « Désinstaller ».

<img src="docs/Linux.png" width="620" alt="La barre sur le panneau d'un bureau Linux">

## Comment ça marche

Les valeurs se mettent à jour chaque seconde. Clique sur l'une d'elles pour ouvrir son panneau, clique ailleurs pour le fermer. L'app démarre avec l'ordinateur. Pour quitter, clic droit sur la barre.

Pour mettre à jour, clique sur une valeur, puis sur « MAJ » en haut à droite : la dernière version s'installe toute seule et garde tes réglages.

Un tiret (–) remplace une valeur que l'ordinateur ne donne pas, par exemple le décodage vidéo sur macOS.

L'app contacte seulement Cloudflare, pour mesurer la latence et trouver ton IP publique, et GitHub quand tu cliques sur « MAJ ».

Licence [MIT](LICENSE). Inspiré de [Stats](https://github.com/exelban/stats) pour macOS.
