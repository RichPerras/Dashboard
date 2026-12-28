# Quiz musical — serveur local (IIS)

Partie synchronisée sur le Wi-Fi de la maison : chacun entre son prénom,
reçoit sa carte 5×5, voit les cartes des autres en miniature avec le
classement, et le dé intégré est partagé — le lancer d'un joueur s'affiche
chez tout le monde. Aucune donnée ne sort du réseau local, aucune base de
données : l'état de partie vit en mémoire, redémarrer l'app repart à neuf.

C'est le pendant « relié » de la carte partageable `cartes-quiz/` et du dé
dans Muse. Ici, tout est dans une seule page servie par une petite API
.NET minimale.

## Contenu

- `Program.cs` — API minimale ASP.NET Core 8, état en mémoire, génération
  des cartes côté serveur (5 couleurs équilibrées 5/5/5/5/4, centre blanc
  étoile jaune, aucune voisine de même couleur).
- `wwwroot/index.html` — la page complète, un seul fichier, FR/EN.
- `QuizMusical.csproj`, `publier.ps1`.

Endpoints : `GET /api/etat`, `POST /api/joueurs`,
`POST /api/joueurs/{id}/marque`, `POST /api/joueurs/{id}/effacer-x`
(bonus), `POST /api/joueurs/{id}/nouvelle-carte`,
`DELETE /api/joueurs/{id}`, `POST /api/de/lancer`,
`POST /api/reinitialiser`. Les téléphones interrogent `/api/etat` aux
2 secondes; pas de WebSockets, largement assez pour des X.

## Prérequis sur ton PC

- **.NET 8 SDK** pour publier (tu l'as probablement déjà).
- **ASP.NET Core 8 Hosting Bundle** pour IIS (le module ANCM). Si IIS
  répond 500.19 ou 502.5, c'est presque toujours ça qui manque.

## Publier et déposer dans IIS

Depuis ce dossier :

```powershell
.\publier.ps1
```

ou directement `dotnet publish -c Release -o publish`. Ensuite :

1. Copie le **contenu** de `publish\` dans le dossier physique du site,
   par exemple `C:\inetpub\quiz-musical\`. Le `web.config` généré par la
   publication fait partie du paquet, ne l'écrase pas.
2. Dans IIS : nouveau site (ou application), chemin physique vers ce
   dossier, liaison HTTP sur un port libre, par exemple **8080**, toutes
   les adresses IP. Pool d'applications en **« Aucun code managé »**
   (No Managed Code), comme pour toute app ASP.NET Core.
3. Pare-feu Windows : règle entrante TCP sur le port choisi (8080),
   profil **Privé** seulement.
4. Adresse à donner à la famille, sur le même Wi-Fi :
   `http://<IP-locale-de-ton-PC>:8080/` — par exemple
   `http://192.168.1.50:8080/`. Ton IP locale : `ipconfig`. Pense à une
   réservation DHCP sur le routeur si tu veux que l'adresse ne bouge pas.

Ton PC doit rester allumé pendant la partie. Rien n'est exposé sur
Internet tant que tu ne rediriges pas de port sur le routeur — ne le fais
pas, ce n'est pas conçu pour ça (aucune authentification).

## Sans IIS, pour un test rapide

```powershell
$env:QUIZ_URLS = "http://0.0.0.0:8080"
dotnet run -c Release
```

Même adresse pour la famille. Ctrl+C arrête tout.

## Comment ça joue

- Prénom → carte générée. Même prénom = même joueur : recharger la page
  ou changer d'appareil retrouve sa carte. Deux personnes ne peuvent donc
  pas partager le même prénom.
- Toucher une case met ou enlève un X, publié au serveur tout de suite.
- Dé : face A débutants ou face B experts, toucher le dé, swipe ↑ ou
  bouton Lancer. Le serveur tire (5 couleurs + Joker noir et or), tout le
  monde voit la catégorie, qui a lancé et la règle. Switch FR/EN par
  appareil.
- Classement : lignes complètes d'abord, puis la ligne la plus avancée,
  puis le nombre de X. 🔥 quand un joueur est à une case d'une ligne,
  🏆 quand il en a une. Miniatures des autres cartes en dessous.
- Bonus face A (catégories ±2 et ±4 ans) : année exacte, le joueur peut
  effacer un X adverse avec le bouton « ⭐ Effacer un X (bonus) », puis en
  touchant le X entouré en pointillés sur la miniature de l'adversaire.
  C'est sur l'honneur, comme autour de la table.
- « Nouvelle carte » régénère sa propre carte. « Réinitialiser la partie
  pour tout le monde » repart à neuf pour tous (confirmation demandée).
- Un joueur qui ne donne plus signe de vie depuis 30 secondes apparaît
  grisé au classement, sa carte reste là.

## Limites assumées

- État en mémoire : redémarrage du pool ou du PC = partie neuve, tout le
  monde rejoint avec son prénom et reçoit une nouvelle carte.
- HTTP local seulement : pas de HTTPS, pas d'installation en app. Pour un
  jeu de famille sur Wi-Fi, c'est voulu.
- Aucune authentification : quiconque est sur ton Wi-Fi et connaît
  l'adresse peut rejoindre, lancer le dé, effacer un X en mode bonus ou
  réinitialiser. C'est un jeu de salon, pas un coffre-fort.
