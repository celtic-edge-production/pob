# Pirate Bomb Party

Party game 2D en réseau (2 à 8 joueurs), Unity 6000.2.15f1, Netcode for GameObjects 2.13.
Patate chaude explosive + phase de construction façon Ultimate Chicken Horse.

## Installation

1. Cloner le dépôt, puis l'ajouter dans Unity Hub (**Add > Add project from disk**).
2. Ouvrir avec **Unity 6000.2.15f1** : les packages s'installent depuis `Packages/manifest.json`
   (Netcode for GameObjects, Multiplayer Services, Multiplayer Play Mode, Input System).
   S'il en manque un : menu **Pirate Bomb > Installer les packages requis**.
3. Si Unity demande d'activer le nouveau Input System → **Yes** (redémarrage).
4. Play depuis `Scenes/Bootstrap` (le jeu y repasse tout seul si on lance une autre scène).

Les scènes, prefabs et sprites générés sont versionnés. *Pirate Bomb > Setup complet du projet* régénère
l'import des sprites, les skins, les objets, les prefabs réseau, les tuiles, les scènes Bootstrap/Menu/Game et les
build settings ; *Reconstruire uniquement les scènes* ne refait que les scènes. **Ne pas les relancer** sur une carte
retouchée à la main : ils l'écrasent.

### Tester à plusieurs dans l'éditeur
- **Window > Multiplayer > Multiplayer Play Mode** → active Player 2/3/4.
- Joueur 1 : *Héberger* (LAN). Les autres : *Rejoindre* avec `127.0.0.1`.
- Pour tester seul : `Data/GameConfig` → `minPlayersToStart = 1`, ou ajouter des bots dans le salon.

### En ligne
- **Steam** : réseau de sortie. Steamworks.NET et le transport SteamNetworkingSockets, en cours d'intégration (roadmap, phase 1).
  En attendant, le code Steam du prototype (`SteamService`, API Facepunch, jamais testé) s'active en installant le package
  `https://github.com/Unity-Technologies/multiplayer-community-contributions.git?path=/Transports/com.community.netcode.transport.facepunch`
  (define `PB_STEAM`, AppID 480 Spacewar en dev, client Steam ouvert). Il sera remplacé en phase 1.
- **Unity Relay** : réservé aux tests dans l'éditeur. Lier le projet à Unity Cloud (**Edit > Project Settings > Services**),
  puis *Créer un salon* et partager le code affiché en bas à gauche (bouton *Copier*). Gratuit dans les limites du
  niveau gratuit d'Unity Gaming Services.
- **EOS** : plus tard, seulement pour l'Epic Games Store ou le jeu croisé.

L'historique de l'ancien projet (PanicOnBoard) est conservé sous le tag `legacy-panic-on-board`.

## Règles implémentées
- Début de manche : un porteur tiré au hasard (jamais la dernière victime si possible).
- Mèche aléatoire entre `fuseMin` et `fuseMax` (22–38 s).
- Passe : toucher un joueur, ou le toucher avec un lancer. Lancer raté → seul le lanceur peut ramasser la bombe.
- **Anti ping-pong** : le passeur est immunisé `passImmunity` s (bouclier coloré), sauf contre un lancer.
- **Surtemps** : sous 10 s, chaque passe remet la mèche à 10 s, puis 8, 6, 4, 2, 0 (= explosion immédiate).
- Explosion : -20 pts à la victime, -10 pts aux autres joueurs pris dans le souffle, détruit les objets posés dans le rayon.
- Pièges : -1 cœur + étourdissement ; au 3e cœur → retour au spawn, -10 pts, +10 pts au poseur du piège.
- Fin dès qu'un joueur atteint 0 point → classement, titres, XP.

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
  UI/         HudUI, MenuUI, UI (fabrique uGUI en code), TextField
Editor/       PirateBombSetup (génération), import des textures, installeur de packages
```
- Mouvement : autorité **propriétaire** (réactif), score/cœurs/bombe : autorité **serveur**.
- Contacts avec les pièges détectés par le propriétaire du joueur puis validés par le serveur.
- Boulets de canon simulés localement sur chaque pair (zéro objet réseau).
- Ajouter un objet : un `ItemDef` dans `PirateBombSetup.ItemDefs` + un `case` dans `BuildPlaceable`.
- Modifier l'arène : tableau `Layout` dans `PirateBombSetup` (`#` bloc, `=` plateforme, `S` spawn, `B` bombe d'entraînement, `c w k t h b x` décor), puis *Reconstruire uniquement les scènes*.

## Crédits
Sprites : Pirate Bomb par Pixel Frog. Police : Pixelify Sans (OFL, voir `Fonts/`). SFX et musique : générés procéduralement pour le projet.