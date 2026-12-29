# SE2-POV Plugin Manager

A plugin manager for Space Engineers 2. Turn your other plugins on and off from the main menu, without relaunching the game, and browse
the plugins other people have made.

[![YouTube](https://img.shields.io/badge/-FF0000?style=flat&logo=youtube&logoColor=white)](https://www.youtube.com/watch?v=Xfa3sFXapBw) **[Watch the video on YouTube](https://www.youtube.com/watch?v=Xfa3sFXapBw)**

**[#SE2Prototypes: more Space Engineers 2 prototypes on YouTube](https://www.youtube.com/hashtag/se2prototypes)**

- **My plugins**: tick the plugins you want to load, untick the ones you don't, press **Apply**, and play. Delete the ones you no longer need, and get them back if you change your mind.
- **Find plugins**: search and sort the public [Space Engineers 2 plugin list](https://github.com/BLUNT-POV/SE2-Plugin-List) in the game. The list is an
  automatic daily scan of public GitHub projects. It is not curated, and nobody has checked the plugins. You download them from the author's page.
- **One launch option**: Steam only needs to know the manager. It starts your other plugins.
- **Clear messages**: every plugin says On, Off or Failed, and why.

It is for plugins only, not for mods. It never downloads or installs a plugin for you.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

The same goes for every plugin you start with it. The manager does not check plugins for you. Scan every download for
viruses and threats before you use it.

## Try it

**Download:** [SE2-POV-Plugin-Manager_v1.0.zip](https://github.com/BLUNT-POV/SE2-POV-Plugin-Manager/releases/download/v1.0/SE2-POV-Plugin-Manager_v1.0.zip)

Found a problem? Tell me on the [Issues page](https://github.com/BLUNT-POV/SE2-POV-Plugin-Manager/issues). If a
plugin says **Failed**, click the text, press **Copy** and paste the report there. Everyone can read it: it shows your plugins
folder and the plugins you have on, but not your Windows user name.

1. Unzip the manager into a folder of its own. Keep `0Harmony.dll` in the same folder as `SE2POVPluginManager.dll`; the manager needs both.
2. Right-click Space Engineers 2 in your Steam Library > Properties > Launch Options, and add
   `-plugins:"[your manager folder]\SE2POVPluginManager.dll"`, with the path of your own folder.
   Take out any other plugins you have there. The manager starts them from now on.
3. Start the game. In the main menu, press **Plugin Manager** beside Workshop.
4. Press **Choose folder** and pick the folder where you keep your plugins. It can be any folder, on any drive.

![The Plugin Manager button beside Workshop in the main menu](images/main-menu.png)

### Updating the Plugin Manager

When there is a newer version, a yellow text at the top of the window says so. The test versions v1.0-test1 and v1.0-test2 do not have that text yet.

1. Quit the game.
2. Unzip the new version and put its files in the folder you already have, over the old ones. Your plugins folder and your ticks are kept.
3. Only from v1.0-test1, when it was called SE2 Plugin Loader: also delete `SE2PluginLoader.dll`, and change the file name in your Steam
   launch options to `SE2POVPluginManager.dll`.

## What it does

### My plugins

![The My plugins list: three plugins are on, each with a trash can to delete it](images/my-plugins.png)

- **Add a plugin:** unzip it into its own folder inside your plugins folder, open the window again, tick its box and press **Apply**.
- **Turn one off:** untick it and press **Apply**.
- **Update one:** unzip the new version into its own folder beside the old one. Tick the new one, untick the old one and press **Apply**. If the old one
  ran since you started the game, quit and start again: Windows keeps the old one loaded until then. After that you can delete the old one.
  Many plugins keep their settings in their own folder, often as `settings.json`. To keep yours, copy that file from the old folder to the new one first.
- **Delete one:** click the trash can at the end of its line. The line turns red while the window asks if you are sure. Its whole folder goes to the Recycle Bin, also its settings.
  Windows keeps a plugin that ran in use until you quit the game. That one is turned off and goes to the Recycle Bin at the next game start.
  Until then, **Undo** brings it back.
- **Get one back:** a deleted plugin stays as a grey line at the bottom of the list until you empty the Recycle Bin. **Restore** puts it back with
  its settings. If it was on when you deleted it, Restore and Undo turn it on again.
- Your choice is kept for the next game start.
- The text beside a plugin tells you what you need to know. Hold the mouse over it to read all of it. Underlined text can be clicked.

![The question before a plugin is deleted: its line is red, with an X in its box](images/delete-plugin.png)

| Text | What it means |
|---|---|
| **On** / **Off** | The plugin is on or off. |
| **Failed**, in red | It could not be turned on or off. Click the text to see why. |
| Turned off. Parts of it may stay on until you quit the game. | The plugin has no way to stop itself. Quit the game to be sure all of it is gone. |
| **Deleted** | It is in the Recycle Bin, or goes there at the next game start. Click **Restore** or **Undo** to get it back. |
| It needs a newer version of Harmony | The plugin needs a newer Harmony than this Plugin Manager has. Look for a newer Plugin Manager. |
| Update available | The plugin list has a newer version. Click to open the author's page. |
| Quit the game and start it again to use this version. | Another version of this plugin ran since you started the game. Your tick is kept. |
| Not used: ... is a newer version of it. | The old and the new version were both ticked. Only the newer one starts. |
| Older file, may not work with the current game version. | Your version is more than 6 months old. |

- **When a plugin fails**, a window tells you what went wrong. **Copy** takes a report with everything the author needs.
  Your Windows user name is taken out of it. If the author's GitHub page is known, the manager can open its Issues page
  for you. Nothing is sent by itself.

### Find plugins

![The Find plugins list, sorted by date, with yellow dates for older plugins](images/find-plugins.png)

- Click a column name to sort. Search looks through the whole list.
- Click a plugin to see its versions and to open the author's page. Download it there.
- A **yellow date** means the newest version is more than 6 months old. It may not work with the current game version.
- The plugins are not tested, and being on the list is not a recommendation.

## Known limits

- Turning a plugin on or off needs no relaunch. Updating a plugin can: the list tells you when.
- **Plugins that add blocks:** if you save a world while such a plugin is off or deleted, its blocks are gone from that save for good.
- A plugin may keep parts of itself on until you quit the game. The list tells you when it has no way to stop itself.
- All plugins share the Harmony that comes with the manager (2.4.3).
- The game does not like Harmony, which many plugins use. When you quit, it can start its crash reporter because of that,
  even though nothing crashed.
- The update text works only when the plugin's folder still has the name of its zip.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## For plugin authors

- Put a `picture.png` or `picture.jpg` in your plugin's folder to show it in the list.
- Put a `link.txt` with your GitHub project address (`https://github.com/owner/project`) in the folder, and players can
  report a problem on your Issues page.
- Let your plugin class implement `IDisposable` and clean up in `Dispose`, so it can be turned off without quitting the game.

## What goes online

The window reads the public plugin list from GitHub when you open it. Without internet, My plugins works without the
update texts. The author's page opens in your own browser, only when you click it.

## Logs

- SE2-POV Plugin Manager: `PluginManager.log`, next to `SE2POVPluginManager.dll`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## License

MIT, see `LICENSE` (`LICENSE.txt` in the zip): use, change and share it, and keep the copyright line and the licence text.

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see `0Harmony-LICENSE.txt`
(in `lib` in the source).

## Build from source

`run-game.ps1` builds the manager, puts a copy in `Deploy` and launches the game. `run-game.ps1 -NoLaunch` only builds.
