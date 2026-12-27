# SE2-POV Plugin Manager

A plugin loader for Space Engineers 2: a prototype plugin (`SE2POVPluginManager.dll`) that turns your other plugins on and off from the main menu,
without restarting the game.

- **My plugins**: tick the plugins you want, press **Apply**, and play.
- **Find plugins**: the public [Space Engineers 2 plugin list](https://github.com/BLUNT-POV/SE2-Plugin-List), to search and sort in the game.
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

**Download:** [SE2-POV-Plugin-Manager_v1.0-test2.zip](https://github.com/BLUNT-POV/SE2-Plugin-Loader/releases/download/v1.0-test2/SE2-POV-Plugin-Manager_v1.0-test2.zip)

This is a test version. Tell me what you find on the [Issues page](https://github.com/BLUNT-POV/SE2-Plugin-Loader/issues). If a
plugin says **Failed**, click the text, press **Copy** and paste the report there. Everyone can read it: it shows your plugins
folder and the plugins you have on, but not your Windows user name.

1. Unzip the manager into a folder of its own. Keep `0Harmony.dll` in the same folder as `SE2POVPluginManager.dll`; the manager needs both.
2. Right-click Space Engineers 2 in your Steam Library > Properties > Launch Options, and add
   `-plugins:"[your manager folder]\SE2POVPluginManager.dll"`, with the path of your own folder.
   Take out any other plugins you have there. The manager starts them from now on.
3. Start the game. In the main menu, press **Plugin Manager** beside Workshop.
4. Press **Choose folder** and pick the folder where you keep your plugins. It can be any folder, on any drive.

### If you have the test version v1.0-test1

It was called SE2 Plugin Loader. Quit the game, delete `SE2PluginLoader.dll` and put the new files in the same folder. Then change
the file name in your Steam launch options to `SE2POVPluginManager.dll`. In the same folder, your plugins folder and your ticks are kept.

## What it does

### My plugins

![The My plugins list: three plugins are on, one is off with a yellow text](images/my-plugins.png)

- **Add a plugin:** unzip it into its own folder inside your plugins folder, open the window again, tick it and press **Apply**.
- **Turn one off:** untick it and press **Apply**.
- Your choice is kept for the next game start.
- The text beside a plugin tells you what you need to know. Hold the mouse over it to read all of it. Underlined text can be clicked.

| Text | What it means |
|---|---|
| **On** / **Off** | The plugin is on or off. |
| **Failed**, in red | It could not be turned on or off. Click the text to see why. |
| Turned off. Parts of it may stay on until you quit the game. | The plugin has no way to stop itself. Quit the game to be sure all of it is gone. |
| It needs a newer version of Harmony | The plugin needs a newer Harmony than this Plugin Manager has. Look for a newer Plugin Manager. |
| Update available | The plugin list has a newer version. Click to open the author's page. |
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

- **Plugins that add blocks:** if you save a world while such a plugin is off, its blocks are gone from that save for good.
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
