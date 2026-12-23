# Panic on Board!

Party game 2D en réseau (2 à 8 joueurs), Unity 6000.2, Netcode for GameObjects.
Patate chaude explosive + phase de construction façon Ultimate Chicken Horse.

## Installation (5 min)

1. Unity Hub → **New project** → Unity 6000.2.x → template **Universal 2D**.
2. Copie le dossier `Assets/PanicOnBoard` dans le dossier `Assets/` du projet.
3. Ouvre le projet : les packages manquants s'installent tout seuls
   (Netcode for GameObjects, Multiplayer Services, Multiplayer Play Mode, Input System).
   Sinon : menu **Panic on Board > Installer les packages requis**.
4. Si Unity demande d'activer le nouveau Input System → **Yes** (redémarrage).
5. Menu **Panic on Board > Setup complet du projet** : import des sprites, skins, objets,
   prefabs réseau, tuiles, scènes Bootstrap/Menu/Game, build settings.
6. Play depuis `Scenes/Bootstrap`.

### Tester à plusieurs dans l'éditeur
- **Window > Multiplayer > Multiplayer Play Mode** → active Player 2/3/4.
- Joueur 1 : *Héberger* (LAN). Les autres : *Rejoindre* avec `127.0.0.1`.
- Pour tester seul : `Data/GameConfig` → `minPlayersToStart = 1`.

### Jouer en ligne (Unity Relay, gratuit en dev)
- **Edit > Project Settings > Services** → lie le projet à un projet Unity Cloud.
- Menu → *Créer un salon* → partage le code affiché en bas à gauche (bouton *Copier*).

### Steam (optionnel, pour la release)
- Package Manager → *Add package from git URL* :
  `https://github.com/Unity-Technologies/multiplayer-community-contributions.git?path=/Transports/com.community.netcode.transport.facepunch`
- Le bouton Steam s'active tout seul (define `PB_STEAM`). AppID 480 (Spacewar) en dev, client Steam ouvert.
- ⚠️ Code Steam écrit à partir de l'API Facepunch, **non testé** : à valider en premier quand tu l'actives.

## Règles implémentées
- Début de manche : un porteur tiré au hasard (jamais la dernière victime si possible).
- Mèche aléatoire entre `fuseMin` et `fuseMax` (22–38 s).
- Passe : toucher un joueur, ou le toucher avec un lancer. Lancer raté → seul le lanceur peut ramasser la bombe.
- **Anti ping-pong** : le passeur est immunisé `passImmunity` s (bouclier coloré), sauf contre un lancer.
- **Surtemps** : sous 10 s, chaque passe remet la mèche à 10 s, puis 8, 6, 4, 2, 0 (= explosion immédiate).
- Explosion : -20 pts à la victime, détruit les objets posés dans le rayon.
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
Editor/       PanicOnBoardSetup (génération), import des textures, installeur de packages
```
- Mouvement : autorité **propriétaire** (réactif), score/cœurs/bombe : autorité **serveur**.
- Contacts avec les pièges détectés par le propriétaire du joueur puis validés par le serveur.
- Boulets de canon simulés localement sur chaque pair (zéro objet réseau).
- Ajouter un objet : un `ItemDef` dans `PanicOnBoardSetup.ItemDefs` + un `case` dans `BuildPlaceable`.
- Modifier l'arène : tableau `Layout` dans `PanicOnBoardSetup` (`#` bloc, `=` plateforme, `S` spawn, `B` bombe d'entraînement, `c w k t h b x` décor), puis *Reconstruire uniquement les scènes*.

## Crédits
Joués dans le jeu (Options > Crédits) : noms dans `Scripts/UI/CreditsText.cs`, licences dans `Resources/Licences/`.

Sprites : Pirate Bomb et Treasure Hunters par Pixel Frog (CC0). Icônes de touches : Kenney (CC0). Police : Pixelify Sans (OFL, voir `Fonts/`). SFX et musique : générés procéduralement pour le projet.
