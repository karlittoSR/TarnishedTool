<div align="center">
  <img height="130" alt="Icon" src="TarnishedTool/Assets/icon.ico">
  <h1 style="display: inline; vertical-align: middle; margin-left: 10px;">TarnishedTool — Speedrun Edition</h1>
</div>

<p>A fork of <a href="https://github.com/borgCode/TarnishedTool">Tarnished Tool</a> by borgCode, tailored for speedrun session workflow. Adds clean session management, richer in-game hotkey feedback, and quality-of-life improvements for runners.</p>

<p>Synced with upstream <b>V1.2.3</b> and its later fixes up to December 2026 — every base-tool feature and fix is included, on top of the Speedrun Edition additions below.</p>

[![Latest Release](https://img.shields.io/github/v/release/karlittoSR/TarnishedTool.svg)](https://github.com/karlittoSR/TarnishedTool/releases/latest)

**This tool is strictly for offline use only, it directly manipulates game memory which violates the Terms of Service and will most likely lead to a ban if you use this online.**

*When attached, the loading screen title in game changes to "TarnishedTool - Speedrun Edition".*

---

## Speedrun Edition — Features

This fork focuses on reliability and workflow improvements for speedrunners: safer session cleanup, predictable hotkey behavior, and small utilities that make practice and runs easier.

### Clean Session Management
* **Closing the tool** (red X / Alt+F4) resets the Player, Travel, Enemy, Target and Utility toggles — Malenia No HP Recovery and No GGR Heal on Load included — uninstalls all hooks, frees the code cave and releases the game process, leaving the game in a vanilla state ready for a run.
* Nothing ever blocks the tool from closing. When the game sits on the main menu the world pointers are null, so toggle values are not written back — game speed is still restored, since it is a global value you can change from the main menu, and hooks, the code cave and the loading-screen title are still restored, and the process handle is released.
* The **Settings tab** options are the exception: No Menu Delay, No Quit Out Message, No Forced Save, Stutter Fix, Disable Achievements and Mute Music are saved preferences, re-applied at every game load and left in place when the tool closes. Restart the game to clear them.

### Game Version Handling
* **Elden Ring 1.17, 1.17.1 and 1.17.2 (`2.7.0.0`–`2.7.2.0`) are supported** by full address tables from upstream. An unknown newer build is treated as the latest known one.
* When Elden Ring updates before the tool has an address table for the new build, addresses are located by **pattern scan** instead, and the tool keeps working.
* Features whose addresses cannot be located on that build are **greyed out** rather than silently doing nothing, and nothing the tool cannot resolve is ever called — an unresolved address used to mean a game crash.
* Every attach writes a full address report to `%APPDATA%\TarnishedTool\diagnostics.log`, and the "new game version" notice appears once per game build.

### Hotkey Notifications
* Every hotkey now shows an **ON / OFF toast notification** (green / red) instead of a generic one-shot popup.
* All notification labels use human-readable names (no raw enum names).
* Only one toast is on screen at a time — the latest one always replaces the previous.
* Notifications are **ON by default**.

### IGT Overlay
* Toggle **Show IGT** in the Utility tab to open a draggable transparent overlay showing current In-Game Time.
* Updates every 16 ms (1-frame precision at 60 fps).
* Overlay position is saved between sessions — drag it wherever you want it.

### Acts Overlay
* Toggle **Show Acts Overlay** in the Target tab to show the locked-on target's recent act history in a draggable transparent overlay.
* During Force Acts sequences, the overlay shows the configured act chain and highlights the act currently observed from the boss.
* The overlay is display-only and does not change Repeat Last Act or Force Act state.
* A **hotkey binding** for the Acts Overlay toggle is available in the Settings tab.

### Auto Force Acts
* Check **Auto** next to the Force Acts button in the Target tab to have the act sequence re-applied automatically when you retry the same boss, instead of pressing the button or the hotkey before every attempt.
* The sequence is only replayed on a target sharing the **NpcThinkParam** of your last manual force. Acts are indices into that param, so a second phase with a different moveset is skipped rather than fed acts that mean something else.
* It is also only replayed on a **fresh fight** — a new enemy instance or a boss back at full HP — so unlocking and relocking mid fight does not restart the sequence.
* Checking the box never affects the target you are currently locked on, only the next one. To follow a different boss, force the sequence manually once on it and Auto tracks that boss from then on.

### Slope Indicator
* Toggle **Slope Indicator** in the Player tab to open a small draggable overlay dot that reads the ground you are running over, so you can tell at a glance whether a jump is worth it.
* **Green** = uphill and **blue** = flat — a jump gains time. **Red** = downhill — a jump loses time. **Grey** = standing still or just loaded, no reading yet.
* The reading is the slope along your direction of travel (rise over distance covered), averaged over the last half second, so it is the same on foot, sprinting or on Torrent, and it does not flicker on stairs, roots or single-frame physics pops.
* The dot starts in the middle of the screen until you drag it. Hover it for the exact gradient. Its position is saved between sessions, and the toggle is bindable to a **hotkey** in the Settings tab.

### Segment Timer
* Open **Segment Timer** in the Advanced tab to practise a boss, skip, or movement segment using **in-game time** — no LiveSplit needed.
* The start is always positional. The finish can be another position or an **Event Flag** transition; the built-in **Scan** button opens the Event Logger to help find the flag ID.
* Timing is automatic and standardized: enter the start radius, leave it to begin, then reach the finish radius or trigger the configured flag to stop. Position checks run every 16 ms.
* The draggable, **stay-on-top** window keeps up to eight session attempts with editable names and deltas. A saved personal best is protected and shown in **gold**; a benchmark imported from another runner is kept separately as a read-only blue **Reference**.
* **Reset to Start** restores the exact starting position and saved character setup, resets nearby enemies, refills HP/FP and flasks, and revives nearby bosses through boss-size-aware reload ranges.
* **Saved Segments** stores named segments with their complete definition and character snapshot: positions/radii or finish flag, equipment, stats, **Scadutree and Revered Spirit Ash blessing levels**, flasks, physick, consumables, **memorized spells** (with the selected slot), and per-weapon Ash of War choices.
* **Folders** organize the library: create, rename and delete folders, nest them, and drag segments or folders to move and reorder them.
* **JSON sharing** can export the selected segment or the complete library. Imports preserve every segment field, skip equivalent definitions, keep the sender's best as a reference, and maintain the recipient's personal PB independently. Versioned exports from the same library round-trip both times exactly.
* Saved segments live in `%AppData%\TarnishedTool\lines.json`; legacy `lines.txt` libraries migrate automatically.

### Other Additions
* **Import from Practice Tool** — import hotkey bindings directly from the Elden Ring Practice Tool, mapping compatible bindings in one click.
* **Change Runes** — set your exact rune count directly (clamped to valid game range).
* **Draw Stable Position** — rendering toggle to display the player's stable position indicator in-game, bindable to a hotkey.
* **No-Clip** now defaults to speed `3`.

---

## Features
This tool offers plenty of features such as:
* Auto-Attaching to the game.
* Saving / Restoring position.
* Character cheats such as: No Death, No Damage, Infinite Items, Stat Editing, No Time Change on Death, and many more.
* Changing the game cycle (Takes into account the bugged scaling of Fia's Champions)
* Grace / Boss warps.
* Custom Location Warps.
* Unlock All Graces & Maps options (with an option to remove the "Map Found" Pop-Up)
* Custom Grace Unlocking Presets (with the ability to unlock on game start)
* Lock Divine Lion's phases / force phases (both Rauh and Belurat)
* Forcing Elden beast to do Elden Stars with specific follow ups.
* Disabling Rykard's Mega attack.
* Disable Ai / Enemies no Death and more
* Boss Revives (with the option to revive back to first encounter, Leda included)
* Phase Transition buttons and a hotkey to trigger the next phase of the main base-game and DLC bosses.
* Malenia No HP Recovery on hits.
* No Godrick's Great Rune healing / FP restoration on load.
* Many options for the locked on target.
* Warping out of uncleared dungeons / during combat.
* Adjusting Game Speed, and speeding the game up while buffing (Speedy Buffing, with an option to allow it in combat).
* Adjusting FPS Cap.
* Editing HP and FP directly.
* Death Counter.
* Damage multiplier, with separate outgoing and incoming factors.
* Disable Cutscenes, no menu delay, and no quitout message.
* No Forced Save, for players who set their save file to read-only.
* No Clip (works with keyboard and mouse)
* Free Cam.
* Rendering Settings such as: Hitbox View, Event view, Sound view, Ragdolls, High/Low Hit, Map Tiles, and more.
* Opening various menus and shops from anywhere.
* Applying / Remove Special Effects as well as seeing active Special Effects on player
* Item Spawn / Mass Spawn / Item preset creation (With the ability to spawn a loadout or a weapon on game start), with fuzzy item search.
* Changing Weather & Day Time.
* Event Flags checking, activating, and deactivating.
* Unlocking All Affinites, and picking exactly which Gestures to unlock.
* Unlocking Summoning Pools, Colosseums and all map landmarks.
* Breaking nearby objects.
* Useful flag scripts like skipping Metyr's Questline, deactivating the snowfield mausoleum, and toggling the DLC clear flag.
* Event Flag Logger.
* Applying / Removing and seeing the Player's Active SpEffects.
* Param Patcher, with import of custom param entries.
* Player Identity (PlayerGameData character type, character type and team type) for when nothing in the world can be interacted with.
* Tarnished Pack items and param entries, with the horse skins flagged to avoid an online ban.
* Character List (NpcManager) with features such as warping to the selected entity, current animation, search by EntityId and NpcParam/ThinkParam, AI Viewer (with String Indexed Numbers) and AI Script injections.
* Debug features such as animation IDs (both player and enemies), Enemy Acts, and forcing an animation onto the target (Play Animation).
* Logo Skip.
* Stutter Fix / Disable Achievements options.




## Credits
- [DSLuaDecompiler](https://github.com/ElaDiDu/DSLuaDecompiler) – For looking at AI scripts  
  by [katalash](https://github.com/katalash) and [ElaDiDu](https://github.com/ElaDiDu)
- [ESDLang](https://github.com/thefifthmatt/ESDLang) – For looking at Npc talk scripts.  
  by [thefifthmatt](https://github.com/thefifthmatt)
- [Smithbox](https://github.com/vawser/Smithbox) - For looking at different game params and maps
  by [vawser](https://github.com/vawser)
- [DarkScript3](https://github.com/AinTunez/DarkScript3) – For looking at EMEVD files by [AinTunez](https://github.com/AinTunez)
- [ERAiAPI](https://eladidu.github.io/readable-ds-lua/index.html) - Documentation for Elden Ring AI
  by [ElaDiDu](https://github.com/ElaDiDu)
- [Recycle](https://www.youtube.com/@1recyclebin1) - For helping with providing a huge amount of ids, the app icon and testing in general.
- [Marshaal](https://www.twitch.tv/marshaal04) - For help with all the boss warp locations.
- [Oppai](https://www.youtube.com/channel/UCFfKUbX6L8a3IO4fbWEIlYw) - For providing lists of graces needed for All Remembrances runs.
- [Bender](https://www.twitch.tv/benderzgreat) - For lots of thorough testing and feedback
- [axd1x8a](https://github.com/axd1x8a), [nex3](https://github.com/nex3) and [ndahn](https://github.com/ndahn) - For working on Elden Ring's ParamDefs and [vawser](https://github.com/vawser) for both working on the ParamDefs as well as giving permissions to borrow them from [Smithbox](https://github.com/vawser/Smithbox).
- [ooloh](https://www.youtube.com/@ooloh/) - For adding Dusk to Set Time.
- [The Grand Archives](https://github.com/The-Grand-Archives) - For Character/Team Type Enums.
