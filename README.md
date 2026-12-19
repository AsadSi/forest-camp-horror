# Forest Camp (working title)

A first-person survival horror game made in **Unity 6** with **C#**. You are alone in a foggy pine forest at night around an abandoned summer camp. Find the four keys that open the camp gate, while four creatures hunt you, one more for every key you pick up.

![The four creatures](docs/images/creatures.jpg)

## How it plays

- Find the **4 keys**: in a cabin, at the end of the lake dock, by the broken bus, and on top of the watchtower.
- With all four, the **gate opens**. Get through it to escape.
- Sprinting is fast but loud and burns stamina. Crouching is slow but quiet.
- Your **flashlight** shows the way, drains its battery, and gets attention.
- Spare **batteries** lie around the camp: one by the campfire and one on the table in each of the other three cabins.
- You can **swim** in the lake. Creatures can't follow you into the water, but they wait on the shore. Swim into the bank to climb out.

| Keys | Creature | Behaviour |
|---|---|---|
| 0 | **The Counselor** | Very tall and always hunting. Hears you sprint and notices your flashlight. |
| 1 | **The Drowned** | Climbs out of the lake. Slow, with sharp hearing, and never leaves the lake area. |
| 2 | **Rootback** | Stands still as a dead tree. Walk past and it lunges on all fours. Crouch to sneak by. |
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

- **Everything is built from code, with no store assets.**
  - **Level:** `Stalker ▸ Build Forest Camp Scene` (`ForestCampBuilder.cs`) generates the scene: terrain, cabins, lake, dock, bus, watchtower, fence, 320 trees, keys, the creatures and their routes. It also bakes the NavMesh.
  - **3D models:** made by Python scripts for Blender (`Tools/Blender/`). Each creature is made of parts whose pivots sit at the joints, so no rig is needed.
  - **Animation:** `MonsterAnimator` swings those parts according to the agent's speed. It also handles Rootback's stump pose, Antler Hollow's stop-motion jerks, and creatures rising out of the lake or ground.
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
