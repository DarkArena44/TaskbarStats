# TaskbarStats

CPU, RAM, disque, réseau et GPU tout à gauche de la barre des tâches de Windows. Un clic sur une valeur ouvre son panneau.

<img src="docs/Bar.png" width="262" alt="La barre : CPU 12 %, RAM 76 %, SSD 57 %, réseau 1 KB/s, GPU 25 %">

<img src="docs/Cpu.png" width="190" alt="Panneau Processeur"> <img src="docs/Ram.png" width="190" alt="Panneau RAM"> <img src="docs/Disk.png" width="190" alt="Panneau Disque"> <img src="docs/Net.png" width="190" alt="Panneau Réseau"> <img src="docs/Gpu.png" width="190" alt="Panneau GPU">

(Images produites par l'app avec des valeurs d'exemple.)

## Installation

1. Télécharge `TaskbarStats.exe` depuis la [dernière version](https://github.com/DarkArena44/TaskbarStats/releases/latest) et range-le dans un dossier où il restera.
2. Lance-le. Il n'est pas signé, donc Windows peut afficher « Windows a protégé votre ordinateur » : clique sur « Informations complémentaires », puis sur « Exécuter quand même ».
3. Clic droit sur la barre, puis « Lancer au démarrage de Windows ».

Il faut Windows 10 ou 11 en 64 bits. Rien d'autre à installer.

Pour désinstaller : décoche le démarrage automatique, clic droit, « Quitter », puis supprime le fichier et le dossier `%TEMP%\.net\TaskbarStats`.

## Utilisation

- Un deuxième clic, un clic ailleurs ou Échap ferme le panneau.
- La molette fait défiler un panneau plus haut que l'écran.
- L'icône de gauche d'un panneau ouvre le Gestionnaire des tâches, celle de droite le menu.
- Si le bouton Démarrer occupe le coin gauche, la barre se place à côté de l'horloge. Si la météo de Windows 11 est affichée à gauche, elle se place juste après.

## Ce qui change par rapport au Mac

- **Police :** celle d'Apple ne peut pas être redistribuée. L'app utilise Inter, ajustée aux mêmes tailles et aux mêmes largeurs.
- **Charge moyenne :** Windows ne la fournit pas. Elle est calculée à partir des cœurs occupés et de la file d'attente du processeur.
- **Cœurs :** les lignes « haute efficacité » et « performance » n'apparaissent que sur les processeurs qui ont les deux types de cœurs.
- **GPU :** « Décodage vidéo » remplace « Utilisation de l'ANE », une puce propre à Apple. « FPS » est la fréquence de l'écran, pas celle du jeu.
- **Réseau par processus :** Windows réserve cette mesure aux administrateurs. Un bouton du panneau relance l'app avec ces droits ; ne l'utilise que si ton exe vient de cette page.
- **Disque par processus :** Windows compte toutes les lectures et écritures d'un programme, y compris sur les autres disques.
- **Température, santé et totaux du disque :** disponibles sur les SSD NVMe. Un tiret s'affiche si le disque ne répond pas.

## Accès à Internet

L'app contacte Cloudflare, et personne d'autre : un ping vers `1.1.1.1` chaque seconde pour la latence (ou une connexion au port 443 si le ping échoue), et `https://www.cloudflare.com/cdn-cgi/trace` pour l'adresse IP publique et le pays (au lancement, à chaque changement de réseau, quand tu cliques sur actualiser et toutes les 30 minutes, ou toutes les 30 secondes en cas d'échec). Aucune mesure ne quitte le PC.

## Compiler

Avec le [SDK .NET 10](https://dotnet.microsoft.com/download) :

```powershell
./build.ps1
```

Le script télécharge la police Inter, vérifie son empreinte et crée `dist\TaskbarStats.exe`. À chaque modification, GitHub Actions compile l'app sur Windows, teste les mesures, puis lance la barre dans une vraie barre des tâches et clique sur chaque valeur ([`tests/live.ps1`](tests/live.ps1)).

## Licences

Code sous licence [MIT](LICENSE). L'apparence reprend celle de [Stats](https://github.com/exelban/stats) pour macOS, d'exelban (MIT) ; ce projet n'est pas lié à ses auteurs. [Inter](https://github.com/rsms/inter) est sous licence SIL Open Font 1.1. Les événements réseau sont lus avec [TraceEvent](https://github.com/microsoft/perfview) de Microsoft (MIT). Le fichier `THIRD-PARTY-NOTICES.txt` de chaque version contient les textes complets.
