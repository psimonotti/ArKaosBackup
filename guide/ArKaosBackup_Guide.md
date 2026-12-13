# ArKaosBackup – User guide

Backing up, moving and launching ArKaos MediaMaster / VideoMapper shows – version 1.4

> Markdown copy of `ArKaosBackup_Guide.html`, which is the version embedded in the program and written into the backup zip. Keep the two in step.

1. [What ArKaosBackup does](#1-what-arkaosbackup-does)
2. [Before you start](#2-before-you-start)
3. [Making a backup](#3-making-a-backup)
4. [Moving a show: launch or restore?](#4-moving-a-show-launch-or-restore)
5. [Launching a show from the extracted zip](#5-launching-a-show-from-the-extracted-zip)
6. [Restoring a show into MediaMaster](#6-restoring-a-show-into-mediamaster)
7. [The video outputs dialog](#7-the-video-outputs-dialog)
8. [Problems and solutions](#8-problems-and-solutions)
9. [Manual migration without ArKaosBackup](#9-manual-migration-without-arkaosbackup)
10. [Command line](#10-command-line)

## 1. What ArKaosBackup does

ArKaosBackup saves everything an ArKaos MediaMaster show needs into **one zip file**, and brings it back on the same PC or on another one. It is a single program, `ArKaosBackup.exe`: nothing to install, it runs on any Windows 10 or 11.

The window has three tabs:

| Tab | What it is for |
|---|---|
| **Backup** | Saves the show of this PC into a zip. |
| **Restore** | Installs a show from a zip into the MediaMaster of this PC, replacing the current one (after making a safety copy). |
| **Launch show** | Runs MediaMaster directly on a show folder extracted from a zip, without installing or copying it. |

A backup contains:

- the MediaMaster **library**: channel patch (the layer → output assignments), cue lists, presets, VideoMapper surfaces and outputs, cached thumbnails;
- `Documents\ArKaos`: other libraries, VideoMapper projects, templates;
- the MediaMaster **preferences** and settings (`AppData\Roaming\ArKaos*`, `AppData\Local\ArKaos*`);
- the ArKaos settings in the **registry** (`HKEY_CURRENT_USER\Software\ArKaos`);
- files elsewhere on disk that the show refers to by full path;
- optionally the **media files** (video, audio, images) and the program itself.

Left out by default: the data of **older MediaMaster versions** (for example the MediaMaster 4 library and settings), which the show does not use.

## 2. Before you start

- **Close MediaMaster and VideoMapper.** MediaMaster writes its files and preferences while it closes: a backup taken with it open may be inconsistent, and a restore or launch is refused while it runs.
- **Use the same MediaMaster version** on both PCs. The program warns you when the versions differ: different versions may read shows, presets and effects differently, or convert the show.
- **Licence.** The licence is on the USB dongle (or in an activation file), not in the backup. On the other PC, plug in the dongle and make sure its driver (Sentinel / HASP) is installed, otherwise MediaMaster starts in demo mode.
- **Disk space.** A backup with media files is as big as the media (several GB). Extracting it needs the same space again.

## 3. Making a backup

![Backup tab](../docs/gui_backup.png)

*The Backup tab.*

1. Run `ArKaosBackup.exe` and open the **Backup** tab.
2. Check the **MediaMaster library**. The program proposes the one MediaMaster opens on this PC (green note); choose another one only if you know you need it.
3. Leave the **Include** items as they are. The last one, **Data of older MediaMaster versions**, is off by default: it is for example the library and the settings of a MediaMaster 4 used before MediaMaster 6. The show does not use them and they can be several GB; tick it only if you want to archive them too. The log lists what was left out.
4. Choose the options:

   | Option | When to use it |
   |---|---|
   | **Include media files too** | To move the whole show in one file (several GB). Without it you get a small backup (tens of MB) with the show data only; the media files must then be copied separately (the program helps, see [section 8](#8-problems-and-solutions)). |
   | **Put this program inside the zip** | On by default. The zip then also contains `ArKaosBackup.exe` and this guide, so on the other PC you only need the zip. |
   | **Verify the backup** | On by default: re-reads every file of the zip after writing it. |

5. Choose where to save the file and press **Create backup**. The log at the bottom shows what was saved; a copy of it is inside the zip (`backup_log.txt`).

> **Tip.** Keep dated backups: the file name contains the PC name, the date and the time. Make one before every important change to the show, and before installing a new MediaMaster version.

## 4. Moving a show: launch or restore?

| | Launch show | Restore |
|---|---|---|
| What happens | MediaMaster runs on the folder where you extracted the zip. Nothing is copied. | The show is installed into the MediaMaster library of this PC. |
| The show of this PC | Untouched. MediaMaster goes back to it when you close the show (option on by default). | Replaced (a safety copy is made first). |
| Good for | Touring, a guest show, a quick test, a spare PC: several shows in different folders. | A PC that will always run this show; a new PC replacing the old one. |
| What you need | The zip extracted into a folder you can write to. | The zip. |

## 5. Launching a show from the extracted zip

![Launch show tab](../docs/gui_launch.png)

*The Launch show tab, opened on an extracted backup.*

1. Copy the zip to the PC and **extract all of it** into a folder, for example `D:\Shows\MyShow` (right click → *Extract All…*). Do not run the program from inside the zip.
2. Close MediaMaster if it is open.
3. Run `ArKaosBackup.exe` from the extracted folder. It opens the **Launch show** tab on that folder by itself.
4. Read the summary:
   - **MediaMaster**: the version the show was last opened with, and the versions installed here. The matching one is selected; a red warning means it is missing.
   - **Media files**: “all present” for a backup with media. For a data-only backup, use **Copy missing media…** first.
5. Press **Launch MediaMaster**. The [video outputs dialog](#7-the-video-outputs-dialog) appears: choose which screen or projector each VideoMapper output goes to, then **Apply and continue**.
6. MediaMaster starts on the show. Keep the ArKaosBackup window open: when MediaMaster closes, it switches MediaMaster back to the library it used before.

> **What changes on the PC.** Only the MediaMaster preferences of the current Windows user, so that MediaMaster opens the extracted folder. A copy of them is kept in the show folder (`_launcher\PreLaunch_…`). Everything else of the show stays inside its folder, and MediaMaster saves its changes there.

- **Switch back now**: use it if you closed the ArKaosBackup window while MediaMaster was running; MediaMaster will then open the previous library again.
- If you move the show folder, just launch it again from the new place: the program adapts it.
- The folder must be writable: not a read-only USB stick or a protected folder.

## 6. Restoring a show into MediaMaster

![Restore tab](../docs/gui_restore.png)

*The Restore tab with a backup loaded.*

1. Close MediaMaster and VideoMapper.
2. Run `ArKaosBackup.exe`, open the **Restore** tab and choose the zip with **Browse…** (or drag the zip onto the program).
3. Check the summary. A version warning, if any, is at the top.
4. Choose where the library goes. The default is the library MediaMaster uses now.
5. Press **Restore**. The program:
   1. asks for confirmation if the MediaMaster version is different;
   2. opens the [video outputs dialog](#7-the-video-outputs-dialog);
   3. checks the backup;
   4. saves a **safety copy** of the current show (`PreRestore_….zip`) in the folder you choose;
   5. writes the show and adapts the paths to this PC and this Windows user;
   6. points MediaMaster to the restored library.
6. For a data-only backup, press **Copy missing media…** and choose the folder or disk with the media files (for example the old library).
7. Start MediaMaster and [check the show](#checking-a-show-after-moving-it).

> **Licence data.** *Also restore the activation/licence data* is ticked automatically only on the same PC. Leave it off on a different PC.

## 7. The video outputs dialog

![Video outputs dialog](../docs/gui_outputs_launch.png)

*The video outputs dialog before a launch.*

VideoMapper ties every output to the **physical screen** it was set up on, through the Windows identifier of that monitor. On another PC, or after changing cables or graphics card, those identifiers no longer match and VideoMapper shows the outputs as disconnected. This is the most common reason why a moved show “has no outputs”.

- At the top you see the screens of this PC. **Identify displays** shows a big number on each of them.
- Below, one row per output of the show, with the VideoMapper surfaces it feeds. For each one choose:
  - **a screen of this PC**;
  - **(no output)**: surfaces, geometry and masks stay intact, the output stays disconnected until you assign it in VideoMapper. Useful when the projectors are not connected yet.
  - **(keep unchanged)**: right on the same PC with the same cabling.
- The program proposes the same screen if it still exists, or a screen with the same name. It refuses two outputs on the same screen.

> **Careful with a single monitor.** An output assigned to the screen you are working on fills it with the show in full screen. On a PC with only one screen, choose **(no output)** for a test.

## 8. Problems and solutions

### Checking a show after moving it

1. MediaMaster opens the right library: its log, `%APPDATA%\ArKaos MediaMaster 6\log.txt`, has a line `Media Library path: …`.
2. In the patch, every layer shows its preview and the right **Output** (for example *Group Front*, *Group Back*).
3. In VideoMapper, every output is on the right screen or projector.
4. Cues and timecode run as expected.

| Problem | Cause and solution |
|---|---|
| Channels without preview (black thumbnails), `Failed to get thumbnail` in the log | The cached thumbnails (`cache` folder of the library) are missing. MediaMaster does **not** rebuild them. Backups from version 1.2 on always contain them; for older backups copy the `cache` folder of the original library by hand. |
| Channels empty, media missing | Data-only backup: use **Copy missing media…** and choose the folder or disk with the media files. The program matches them by path, or by name and size. |
| Outputs disconnected, nothing on the projectors | The outputs are tied to the screens of the old PC. Assign them in the video outputs dialog, or in VideoMapper. |
| Layers lost their outputs (all on *All Outputs* or none) | MediaMaster was started on the show without its VideoMapper outputs (for example with default preferences) and rewrote the patch. Close MediaMaster without saving and restore or launch the backup again. Never start MediaMaster on a show of which you have no backup. |
| “(demo)” in the title, licence error | Dongle missing or driver not installed. Not related to the backup. |
| “Close these ArKaos programs first” | MediaMaster, VideoMapper or another ArKaos program is still running (also check the tray and Task Manager). |
| Version warning | Install the MediaMaster version the show was made with (it is in the warning) or accept the risk. |
| MediaMaster still opens the show after a launch | The ArKaosBackup window was closed before MediaMaster. Run the program from the show folder and press **Switch back now**. |
| “Access denied” / folder not writable | Extract the show into a folder of your own (for example `D:\Shows` or your Documents), not into `Program Files` or a read-only drive. |

## 9. Manual migration without ArKaosBackup

This is how to move a show by hand, for example when the program is not available. It is what ArKaosBackup does for you; done by hand it needs care, because MediaMaster keeps some settings outside the library and ties the video outputs to the physical screens.

> **The golden rule.** On the new PC, **do not start MediaMaster before the preferences and the library are in place**. If MediaMaster starts with its default preferences and then opens the show, it can rewrite the channel patch without the VideoMapper outputs: the layers lose their output assignments. Always keep an untouched copy of the original files until the show has been checked.

### 9.1 Where the show lives

| What | Where (default) | Contents |
|---|---|---|
| **Library** | `Documents\ArKaos\MediaMaster\Library v6` (or the folder chosen in MediaMaster) | `SimpleModeShow\PatchFile_*.mmtc` (channel patch and layer outputs), `Settings.mmtm`, cue lists, presets, `LibraryState.mlsn`, `dmx_patch`, `VideoMapper\` (`Mapping.xml`, `Outputs.xml`, geometry, soft edge), `cache\` (thumbnails), texts, masks, **media files** |
| Other ArKaos documents | `Documents\ArKaos` | other libraries, VideoMapper projects (`.vmp`), controller templates |
| **Preferences** | `%APPDATA%\ArKaos MediaMaster 6\` | `MediaMasterPreferences.prefs`: **library path**, audio device, Art-Net, render settings; other settings files; logs |
| Other settings | `%APPDATA%\ArKaos*`, `%LOCALAPPDATA%\ArKaos*` | settings of other ArKaos programs, MediaHub cache |
| Registry | `HKEY_CURRENT_USER\Software\ArKaos` | VideoMapper and MediaMaster settings, activation data |

Type `%APPDATA%` or `%LOCALAPPDATA%` in the address bar of File Explorer to open those folders.

### 9.2 On the old PC: collect the files

1. **Write down the MediaMaster version**: it is in the name of the folder under `C:\Program Files` (for example `ArKaos MediaMaster 6.1.1`) and on the first lines of `%APPDATA%\ArKaos MediaMaster 6\log.txt`.
2. **Find the library in use**: the log has a line `Media Library path: …`.
3. **Close MediaMaster and VideoMapper.**
4. **Copy, onto a disk or into a folder:**
   - the whole **library** folder, with every subfolder, including `cache` and the media files;
   - `Documents\ArKaos` (without the library if it is inside, you already have it);
   - the folders `%APPDATA%\ArKaos*` and `%LOCALAPPDATA%\ArKaos*`;
   - the registry: open a Command Prompt and run `reg export HKCU\Software\ArKaos ArKaos.reg`
5. **Look for files outside the library** that the show refers to by full path: open `VideoMapper\Mapping.xml` with Notepad and search for `:\`. Copy those files too and write down their path.
6. **Write down the outputs**: in VideoMapper, note which screen or projector each output goes to, and the resolution. Also take a screenshot of the patch with the **Output** of every layer: it is your reference for the check at the end.

> **Extra copy of the patch.** MediaMaster's own show export (`.mms` file) contains the `SimpleModeShow` folder, that is the channel patch with the layer outputs. It does not contain the VideoMapper, the preferences or the registry, so it does not replace the steps above, but it is a useful second copy.

### 9.3 On the new PC: put the files in place

1. **Install the same MediaMaster version.** Plug in the licence dongle and install its driver. **Do not start MediaMaster yet** (if the installer starts it, close it at once without opening anything).
2. **Copy the library to the same path as on the old PC** if you can (same drive, same folder names, same Windows user name). The preferences then work as they are.
3. **Copy `Documents\ArKaos`** and the files outside the library, to the same paths.
4. **Copy the preferences:** the `%APPDATA%\ArKaos*` and `%LOCALAPPDATA%\ArKaos*` folders into the same places for the new user. If MediaMaster has already run on this PC, rename its existing folders first (e.g. `ArKaos MediaMaster 6.old`).
5. **Import the registry**: double-click `ArKaos.reg` (or `reg import ArKaos.reg`).
   - On a **different** PC, first remove from the file the activation values: in the `[HKEY_CURRENT_USER\Software\ArKaos\MediaMaster…]` sections, the lines whose name is a long code such as `"689053FA-0933-4037-…"=`. They belong to the old PC.
   - If the Windows user name or the folders are different, replace the old paths in the file (search for `C:\\Users\\`, written with double backslashes) before importing.

> **If the library must be in a different folder.** The library path is stored in `MediaMasterPreferences.prefs`, a binary file that cannot be edited with Notepad. You then have to choose the library from MediaMaster's own preferences after starting it, which means starting MediaMaster before the library is in its preferences: do it only with a copy of the library kept aside, and check the layer outputs immediately (see 9.5). With ArKaosBackup this case is handled automatically.
>
> Also `%APPDATA%\ArKaos MediaMaster 4\…_preferences.xml` (`LIBRARYROOTFOLDER`, older versions) and the VideoMapper source folders in the registry contain paths: adapt them with Notepad / the `.reg` file.

### 9.4 Reconnecting the VideoMapper outputs

The outputs are linked to the old PC's monitors by an identifier in `VideoMapper\Mapping.xml`:

```xml
<OUTPUT ID="3108778157" Name="…" ADAPTER_OUTPUT_ID="\Registry\Machine\System\CurrentControlSet\Control\Class\{4d36e96e-e325-11ce-bfc1-08002be10318}\0041" …>
```

The last part (`0041`) is the number Windows gave that monitor on the old PC. On the new PC the numbers are different, so the outputs appear disconnected. Two ways to fix it:

1. **In VideoMapper (recommended):** start MediaMaster (after 9.3), open VideoMapper and assign every output to the right screen or projector, using the notes you took in 9.2. Surfaces, geometry and masks are kept.
2. **In the file (advanced),** with MediaMaster closed and a copy of `Mapping.xml` kept aside:
   - find the number of each screen of the new PC: *Device Manager → Monitors → the monitor → Properties → Details → Driver key*, which ends with `\00NN`;
   - in `Mapping.xml`, replace the old number with the new one in `ADAPTER_OUTPUT_ID` and in the `uid="…"` of the `<ARRANGEMENT>` lines of the same output group that have exactly the same value;
   - two outputs must never get the same number.

### 9.5 First start and check

1. Start MediaMaster. Check in `%APPDATA%\ArKaos MediaMaster 6\log.txt` that `Media Library path` is the copied library.
2. Compare the patch with your screenshot: every layer must have its preview and the same **Output**. If the outputs are gone, close MediaMaster, put back the original `SimpleModeShow` folder from your copy and find out what was missing (usually the preferences or the VideoMapper files).
3. If the previews are black, the `cache` folder of the library was not copied: MediaMaster does not rebuild it.
4. Check VideoMapper, the cues, audio and Art-Net/DMX.
5. Keep the copy of the old files until the show has run at least once.

### 9.6 Checklist

- [ ] Same MediaMaster version installed, dongle and driver working
- [ ] Library copied entirely (with `cache` and media), at the same path if possible
- [ ] `Documents\ArKaos` and files outside the library copied
- [ ] `%APPDATA%\ArKaos*` and `%LOCALAPPDATA%\ArKaos*` copied **before** the first start
- [ ] Registry imported (without activation values on another PC; paths adapted)
- [ ] VideoMapper outputs reassigned to the screens of this PC
- [ ] Log shows the right library; layer outputs and previews as on the old PC
- [ ] Copy of the old files kept until the show has run

## 10. Command line

For automation. Without arguments the program opens the window.

```
ArKaosBackup.exe /backup  <file.zip> [/library <dir>] [/media] [/program] [/oldversions] [/noverify] [/force]
ArKaosBackup.exe /restore [<file>] [/library <dir>] [/safetydir <dir>] [/licence] [/nomirror] [/force]
                 [/outputs auto | ID=n,ID=none,ID=keep,...]
ArKaosBackup.exe /copymedia [<file>] [/library <dir>] /from <dir>
ArKaosBackup.exe /inspect [<file>]
ArKaosBackup.exe /videomapper [<file>]
ArKaosBackup.exe /launch [<folder>] [/mediamaster <version|exe>] [/outputs ...] [/wait]
ArKaosBackup.exe /switchback [<folder>]
```

- Every command accepts `/log <file>`. Exit code: 0 ok, 1 error, 2 completed with warnings.
- `/videomapper` lists the output IDs of a backup and the screens of this PC, for `/outputs`.
- `/sandbox <dir> /user <name>` simulates a user inside a folder: a safe way to try a restore without touching real data.
