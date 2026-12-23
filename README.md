# Panic on Board!

Party game 2D en réseau (2 à 8 joueurs), 6000.3.9f1, Netcode for GameObjects 2.13.
Patate chaude explosive + phase de construction façon Ultimate Chicken Horse.

## Installation

1. Cloner le dépôt, puis l'ajouter dans Unity Hub (**Add > Add project from disk**).
2. Ouvrir avec **6000.3.9f1** : les packages s'installent depuis `Packages/manifest.json`
   (Netcode for GameObjects, Multiplayer Services, Multiplayer Play Mode, Input System).
   S'il en manque un : menu **Panic on Board > Installer les packages requis**.
3. Si Unity demande d'activer le nouveau Input System → **Yes** (redémarrage).
4. Play depuis `Scenes/Bootstrap` (le jeu y repasse tout seul si on lance une autre scène).

Les scènes, prefabs, données et sprites générés sont versionnés : ce sont eux qui font foi, et on peut les
retoucher à la main. *Panic on Board > Setup complet du projet* ne crée que ce qui manque (import des sprites,
données, prefabs, scènes, build settings) et ne touche à rien de ce qui existe.
Pour écraser volontairement, *Panic on Board > Régénérer* propose quatre menus, chacun avec une confirmation :
*Données* (objets, skins, chromas, effets, sons ; pas `GameConfig`), *Prefabs*, *Scènes* et *Carte L'Archipel seulement*. Ils remettent ces
éléments aux valeurs du code et effacent les retouches faites à la main.

### Tester à plusieurs dans l'éditeur
- **Window > Multiplayer > Multiplayer Play Mode** → active Player 2/3/4.
- Joueur 1 : *Jouer > Réseau local > Héberger*. Les autres : *Jouer > Réseau local > Rejoindre* avec `127.0.0.1`.
- Pour tester seul : `Data/GameConfig` → `minPlayersToStart = 1`, ou ajouter des bots dans le salon.

### Partie locale
*Jouer > Partie locale > Jouer ici* : jusqu'à 4 joueurs devant le même écran, avec ou sans bots, sans réseau. Chacun prend sa place dans le salon
en appuyant sur Espace ou A, avec le clavier (et la souris) ou sa manette : le premier est le joueur 1, celui du profil et de l'XP. Pour changer de
commande ou rendre sa place, ouvrir la pause dans le salon avec la sienne. La pause arrête vraiment la partie ; elle s'ouvre toute seule si une
manette se débranche. Dans le code : `Couch` (places et appareils), `LocalService` (hôte sans connexion), `PlayerState.IsHere / IsYou / IsMe`.

### En ligne
- **Steam** : réseau de sortie, par code de salon ou invitation (Steamworks.NET et le transport SteamNetworkingSockets,
  AppID 480 Spacewar en dev, client Steam ouvert).
- **Unity Relay** : réservé aux tests dans l'éditeur (onglets Steam / Relay du menu). Lier le projet à Unity Cloud
  (**Edit > Project Settings > Services**), puis *Créer un salon* et partager le code affiché en bas à gauche (bouton
  *Copier*). Gratuit dans les limites du niveau gratuit d'Unity Gaming Services. Pour un build de test sans Steam,
  ajouter le define `PB_RELAY_IN_BUILD` (**Project Settings > Player > Scripting Define Symbols**).
- **EOS** : plus tard, seulement pour l'Epic Games Store ou le jeu croisé.

L'historique de l'ancien projet (PanicOnBoard) est conservé sous le tag `legacy-panic-on-board`.

### Fabriquer le jeu (Windows, Linux, Steam Deck)
- *Panic on Board > Builds > Windows*, *Linux et Steam Deck* ou *Les deux* : le résultat est dans `Builds/Windows` et `Builds/Linux`, à côté de `Assets`.
- Pour Linux, installer une fois le module **Linux Build Support (Mono)** : Unity Hub > Installs > roue dentée > Add modules.
- Un dossier copié à la main sur Linux perd le droit d'être lancé : `chmod +x PanicOnBoard.x86_64`.
- Sur Steam Deck, la version Windows se lance aussi (par Proton) : comparer les deux avant de choisir laquelle mettre sur Steam.

## Règles implémentées
- Début de manche : un porteur tiré au hasard (jamais la dernière victime si possible).
- Mèche aléatoire entre `fuseMin` et `fuseMax` (22–38 s).
- Passe : toucher un joueur, ou le toucher avec un lancer. Lancer raté → seul le lanceur peut ramasser la bombe.
- **Anti ping-pong** : le passeur est immunisé `passImmunity` s (bouclier coloré), sauf contre un lancer.
- **Surtemps** : sous 10 s, chaque passe remet la mèche à 10 s, puis 8, 6, 4, 2, 0 (= explosion immédiate).
- Explosion : -20 pts à la victime, -10 pts aux autres joueurs pris dans le souffle, détruit les objets posés dans le rayon.
- Pièges : -1 cœur + étourdissement ; au 3e cœur → retour au spawn, -10 pts, +10 pts au poseur du piège.
- Fin dès qu'un joueur atteint 0 point → classement, titres, XP.

## Ajouter un personnage
1. Un dossier dans `Art/Pack`, avec un sous-dossier par animation (`1-Idle`, `2-Run`, `4-Jump`...) et une image par pose.
2. Son nom dans `CharacterPivots` (`PanicOnBoardTextureImporter`) : milieu du corps en largeur, pieds en bas. Sans cette ligne, il flotte et ses tenues ne se recolorent pas.
3. Une ligne dans `BuildSkins` (nom, sens du regard, niveau, main) et ses couleurs de vêtements dans `Palette` (`PanicOnBoardSetup`).
4. *Panic on Board > Setup complet du projet* crée sa fiche dans `Data/Skins`. L'écran *Mon pirate* le montre tout seul, avec des pages au-delà de 6.

Toujours ajouter à la **fin** de la liste : le profil des joueurs retient le numéro du personnage.

## Contrôles
| Action | Clavier / souris (ZQSD = WASD physique) | Manette |
|---|---|---|
| Bouger | ZQSD / flèches | Stick gauche |
| Sauter (double saut) | Espace | A |
| Dash | Maj gauche / clic droit | B / RB |
| Lancer la bombe | Clic gauche (visée souris) / J / F | X / RT (stick droit) |
| Descendre d'une plateforme | Bas + Saut | Bas + A |
| Provoquer | T | Y |
| Lobby : perso / couleur | C / V | LB / LT |
| Lancer la partie (hôte) | Entrée | Start |
| Construction : poser / tourner | Clic / R | A / RB |
| Pause | Échap | Select |

## Architecture
```
Scripts/
  Core/       GameConfig (tout le tuning), GameDatabase (Resources), SkinData, ItemData, Profile (XP/déblocages)
  Net/        NetBootstrap (NetworkManager, approbation, hôte/client), services IP / Relay / Steam
  Gameplay/   GameManager (machine à états serveur), Bomb, PlayerState/Controller/Visual, BuildManager, ArenaMap
  Placeables/ Placeable (base), Spikes, Cannon(+CannonBall local), PowderKeg, Potion (soin/vitesse/poison)
  Juice/      CameraRig (shake/punch), TimeFx (hitstop/ralenti), Fx (particules), AudioFx, SpriteAnimator
  UI/         HudUI, LobbyPanel (salon : code ou places locales, carte, mode, bots), MenuUI, MenuVoyage (décor et trajets de caméra du menu), SeaBackdrop (ciel, nuages et mer animés), LoadingCurtain (écran noir vers le lobby), OptionsPage (options du menu), OptionsPanel (options de la pause), UI (fabrique uGUI en code), TextField
Editor/       PanicOnBoardSetup (génération), import des textures, installeur de packages
```
- Mouvement : autorité **propriétaire** (réactif), score/cœurs/bombe : autorité **serveur**.
- Contacts avec les pièges détectés par le propriétaire du joueur puis validés par le serveur.
- Boulets de canon simulés localement sur chaque pair (zéro objet réseau).
- Ajouter un objet : un `ItemDef` dans `PanicOnBoardSetup.ItemDefs` + un `case` dans `BuildPlaceable`, puis le setup complet (il crée l'asset et le prefab manquants). Ce que fait l'objet (règle de pose, ce qui le tient, aperçu, danger et choix de l'emplacement pour les bots) se décrit dans sa classe `Placeable` en surchargeant `PlacementAllowed`, `SupportSide`, `RidesPlatforms`, `DrawPreview`, `MarkDanger` et `BotPlacementScore`.
- Modifier l'arène : tableau `Layout` dans `PanicOnBoardSetup` (`#` bloc, `=` plateforme, `S` spawn, `B` bombe d'entraînement, `c w k t h b x` décor), puis *Régénérer > Scènes* (écrase les cinq scènes).

## Crédits
Joués dans le jeu (Options > Crédits) : noms dans `Scripts/UI/CreditsText.cs`, licences dans `Resources/Licences/`.

Sprites : Pirate Bomb et Treasure Hunters par Pixel Frog (CC0). Icônes de touches : Kenney (CC0). Police : Pixelify Sans (OFL, voir `Fonts/`). SFX et musique : générés procéduralement pour le projet.