# TaskbarStats

CPU, RAM, disque, réseau et GPU à gauche de la barre des tâches de Windows.

<img src="docs/Bar.png" width="270" alt="La barre dans la barre des tâches">

<img src="docs/Cpu.png" width="160" alt="Panneau Processeur"> <img src="docs/Ram.png" width="160" alt="Panneau RAM"> <img src="docs/Disk.png" width="160" alt="Panneau Disque"> <img src="docs/Net.png" width="160" alt="Panneau Réseau"> <img src="docs/Gpu.png" width="160" alt="Panneau GPU">

## Installer

1. Télécharge [TaskbarStats.msi](https://github.com/DarkArena44/TaskbarStats/releases/latest/download/TaskbarStats.msi) (Windows 10 ou 11, 64 bits).
2. Ouvre-le. Si Windows le bloque, clique sur « Informations complémentaires », puis « Exécuter quand même ».
3. Choisis le dossier, coche ou non le démarrage avec Windows, puis clique sur « Installer ». Aucun droit administrateur n'est demandé.

<img src="docs/Setup.png" width="492" alt="La fenêtre d'installation">

Ensuite, TaskbarStats est dans le menu Démarrer. Pour mettre à jour, ouvre le nouveau `.msi`. Pour désinstaller, va dans Paramètres > Applications.

## Comment ça marche

Les valeurs se mettent à jour chaque seconde. Clique sur l'une d'elles pour ouvrir son panneau, clique ailleurs pour le fermer. Pour quitter, clic droit sur la barre.

L'app contacte seulement Cloudflare, pour mesurer la latence et trouver ton IP publique.

Licence [MIT](LICENSE). Inspiré de [Stats](https://github.com/exelban/stats) pour macOS.
