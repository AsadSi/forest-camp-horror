# Forest Camp (working title)

A first-person survival horror game made in **Unity 6** with **C#**. You are alone in a foggy pine forest at night around an abandoned summer camp. Find the four keys that open the camp gate, while four creatures hunt you, one more for every key you pick up.

![The four creatures](docs/images/creatures.jpg)

## How it plays

- Find the **4 keys**: on a cabin porch, at the end of the lake pier, by the broken bus, and in the cabin at the top of the watchtower. Climb its ladder by holding W at the bottom; press S at the hatch to climb down. Creatures can't climb.
- With all four, the **gate opens**. Get through it to escape.
- Sprinting is fast but loud and burns stamina. Crouching is slow but quiet.
- Your **flashlight** shows the way, drains its battery, and gets attention.
- Spare **batteries** lie around the camp: one by the campfire and one on the table in each of the other three cabins.
- A **friend**, Alleyana, follows you. She tells you where keys might be and shouts when something starts chasing you. Creatures ignore her. (Her model is local-only, like the zombie; without it the game builds without her.)
- You can **swim** in the lake. Creatures can't follow you into the water, but they wait on the shore. Swim into the bank to climb out.

| Keys | Creature | Behaviour |
|---|---|---|
| 0 | **The Dead Camper** | A shambling zombie, always hunting. Hears you sprint and notices your flashlight. |
| 1 | **The Drowned** | Climbs out of the lake. Slow, with sharp hearing, and never leaves the lake area. |
| 2 | **The Watcher** | Stands motionless among the trees and slowly turns to face you. Walk close and she glides at you. Crouch to sneak by. |
| 3 | **Antler Hollow** | Fast and jerky, like stop-motion. It **cannot move while your flashlight is on it**. |

Creatures walk on a NavMesh and never teleport. Each one patrols, investigates noises, chases on sight, searches where it lost you, then goes back to patrolling. Every key makes them a little faster and sharper.

### Controls

| Key | Action |
|---|---|
| WASD | Move |
| Mouse | Look |
| Shift | Sprint |
| Ctrl / C | Crouch |
| F | Flashlight |
| Esc | Pause (resume, restart, quit) |
| R | Restart after winning or dying |

## Technical highlights

- **Almost everything is built from code.** The exceptions are downloaded scenery and creature models (see Credits).
  - **Level:** `Stalker ▸ Build Forest Camp Scene` (`ForestCampBuilder.cs`) generates the scene: terrain, cabins, lake, dock, bus, watchtower, fence, 320 trees (downloaded pines plus our own dead trees), keys, the creatures and their routes. It also bakes the NavMesh.
  - **3D models:** Antler Hollow and the dead trees are made by Python scripts for Blender (`Tools/Blender/`). `convert_gltf.py` turns downloaded glTF models into FBX for Unity. Each creature is made of parts whose pivots sit at the joints, so no rig is needed.
  - **Animation:** the downloaded creatures play their own rigged clips through `RiggedCreatureAnimator`, sped up or slowed to match how fast they move. For our own model, `MonsterAnimator` swings Antler Hollow's parts according to the agent's speed. It also handles Rootback's stump pose, Antler Hollow's stop-motion jerks, and creatures rising out of the lake or ground.
  - **Sound:** `SoundSynth` creates every sound at runtime from noise, oscillators, filters and envelopes: wind, footsteps, wood cracks, bone clicks, a gate creak, chase stingers, howls and a heartbeat.
- **AI:** `MonsterAI` is a state machine (Dormant → Patrol → Investigate → Chase → Search, plus Rooted). It uses line-of-sight raycasts, hearing that depends on noise, and options per creature for ambush, freezing in light and territory.
- **Tension:** the heartbeat, film grain, vignette and colour fringing grow stronger as the nearest awake creature gets closer, through a URP Volume.
- **Event-driven:** the HUD, audio and gate listen to `GameManager`, `MonsterAI` and `Flashlight` events instead of polling.

![Antler Hollow frozen in the flashlight](docs/images/antler-frozen.jpg)

### Project layout

```
Assets/Scripts/            gameplay: player, flashlight, keys, gate, AI, animation, HUD, tension
Assets/Scripts/Audio/      procedural sound synth and the player / creature / ambient audio
Assets/Scripts/Editor/     scene builder and Blender model import settings
Assets/Art/                FBX models exported by the Blender scripts
Assets/Generated/          materials, post-processing profile and NavMesh made by the builder
Tools/Blender/             build_monsters.py, build_props.py
```

## Running it

1. Open the project in **Unity 6000.7** or newer. It needs URP, Input System and AI Navigation, which are already in `Packages/manifest.json`.
2. Open `Assets/Scenes/ForestCamp.unity` and press Play.

To regenerate content after changing it:

```bash
blender -b --factory-startup --python Tools/Blender/build_monsters.py
```

```bash
blender -b --factory-startup --python Tools/Blender/build_props.py
```

Then rebuild the level with **Stalker ▸ Build Forest Camp Scene** in Unity.

![Rootback posing as a dead stump](docs/images/rootback.jpg)

## Credits

These scenery models are used under [CC BY 4.0](http://creativecommons.org/licenses/by/4.0/). Their textures were downscaled and darkened to fit the game:

- "[Pine Tree - PS1 Low Poly](https://sketchfab.com/3d-models/pine-tree-ps1-low-poly-d71ceeb303644e649d09fe8038aa5e47)" by [Wersaus33](https://sketchfab.com/wersaus33)
- "[Worn Shed PBR Game-Ready](https://sketchfab.com/3d-models/worn-shed-pbr-game-ready-be6edd62e55a4f9a99da940fc164a5b9)" by [donnichols](https://sketchfab.com/donnichols)
- "[Abandoned School Bus - Rusty Low Poly bus](https://sketchfab.com/3d-models/abandoned-school-bus-rusty-low-poly-bus-3711f6512b5d4a8fb15c6a6a1ffb1dfc)" by [nyronix](https://sketchfab.com/nyronix)
- "[Wooden Watchtower](https://sketchfab.com/3d-models/wooden-watchtower-6ae46294301a480c8c6d4968ec2cdb76)" by [MaX3Dd](https://sketchfab.com/MaX3Dd)
- "[Simple Wooden Pier or Dock](https://sketchfab.com/3d-models/simple-wooden-pier-or-dock-5bf117cb734a46559d10971c3098165c)" by [Jungle Jim](https://sketchfab.com/jungle_jim)

- "[3D Anime Character girl for Blender](https://sketchfab.com/3d-models/3d-anime-character-girl-for-blender-906b6874327844de9f794c7986127f3f)" by [CGBlender](https://sketchfab.com/CGBlender) (The Watcher)
- "Miss Galaxy" (The Drowned): CC BY 4.0, from Sketchfab

**Not in this repository:** The Dead Camper uses "[Polyart Zombies with Animations Free Pack](https://sketchfab.com/3d-models/polyart-zombies-with-animations-free-pack-d9bcfdd88f5348549bc947226af7c314)" by [denysalmaral](https://sketchfab.com/denysalmaral). Its Sketchfab Standard licence allows use in the game but not sharing the raw file. To build the game yourself, download its FBX and put `zombie_ani_player.fbx` as `Assets/Art/LocalOnly/Zombie/Zombie.fbx` with `world_people_colors.png` next to it.

Everything else (code, Antler Hollow, dead trees, sounds, level) was made for this project.
