# TaskbarStats

CPU, RAM, disque, réseau et GPU à gauche de la barre des tâches de Windows.

<img src="docs/Bar.png" width="398" alt="La barre dans la barre des tâches">

<img src="docs/Cpu.png" width="160" alt="Panneau Processeur"> <img src="docs/Ram.png" width="160" alt="Panneau RAM"> <img src="docs/Disk.png" width="160" alt="Panneau Disque"> <img src="docs/Net.png" width="160" alt="Panneau Réseau"> <img src="docs/Gpu.png" width="160" alt="Panneau GPU">

## Installer

1. Télécharge [TaskbarStats-Setup.exe](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats-Setup.exe) (Windows 10 ou 11, 64 bits).
2. Ouvre-le. Si Windows le bloque, clique sur « Informations complémentaires », puis « Exécuter quand même ».
3. Clique sur « Suivant », choisis le dossier, puis clique sur « Installer ». Aucun droit administrateur n'est demandé.

<img src="docs/Setup.png" width="596" alt="La fenêtre d'installation">

Pour mettre à jour, clique sur une valeur, puis sur « MAJ » en haut à droite : la dernière version s'installe toute seule et garde tes réglages. Pour désinstaller, va dans Paramètres > Applications.

## Comment ça marche

Les valeurs se mettent à jour chaque seconde. Clique sur l'une d'elles pour ouvrir son panneau, clique ailleurs pour le fermer. Pour quitter, clic droit sur la barre.

L'app contacte seulement Cloudflare, pour mesurer la latence et trouver ton IP publique, et GitHub quand tu cliques sur « MAJ ».

Licence [MIT](LICENSE). Inspiré de [Stats](https://github.com/exelban/stats) pour macOS.
