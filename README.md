# ArKaosBackup

ArKaosBackup backs up and restores the data of **ArKaos MediaMaster** and its **VideoMapper**. Use it to move a show to another machine, or to keep dated copies of it.

* **One portable executable.** `dist\ArKaosBackup.exe` is about 400 KB (the user guide is embedded), needs no installation and has no dependencies. It runs on .NET Framework 4.8, which ships with Windows 10 and 11.
* **One backup file.** The backup is a ZIP. It can also contain the program itself, so that the extracted zip can **launch the show in place** (see below).
* **No assumptions about the setup.**
  * It finds the library and the preferences by itself, or you choose them.
  * It restores for the user who runs it, even if that is not the user who made the backup.
  * It can restore into a different folder.

![Backup tab](docs/gui_backup.png)

## Backup types

| Option | Contents | Typical size |
|---|---|---|
| default | Show **data only**: patch, cues, presets, VideoMapper, preferences, registry, cached thumbnails | tens of MB (78 MB here) |
| **Include media files** | Also every video, audio, image, Flash and graphics source file. **The whole show in one file.** | GB |
| **Put this program inside the zip** (on by default) | Adds `ArKaosBackup.exe` and the **user guide** (`ArKaosBackup Guide.html`) to the root of the zip: extract the zip anywhere and run it to **launch the show from that folder** or to restore it | as above, plus about 650 KB |

### Data of older MediaMaster versions (left out by default)

Next to MediaMaster 6 there may be the data of an older version, for example MediaMaster 4: its library (`Documents\ArKaos\MediaMaster\Library`, 2.3 GB on this PC) and its settings (`AppData\Roaming\ArKaos MediaMaster 4`). The show does not use them, so they are **left out by default**.

* The program finds them by version: the `ArKaos MediaMaster N` folders with N lower than the version in use, and the library their preferences name (`LIBRARYROOTFOLDER`).
* A library in use, or one inside or around it, is never left out.
* The log and the summary list what was left out. The manifest records it under `LeftOut`.
* To include them, tick **Data of older MediaMaster versions** or use `/oldversions`.

### Data-only backups

* A data-only backup leaves out the **media files**:
  * video and audio;
  * images: png, jpg, gif, bmp, tif, psd, exr...;
  * Flash: `.swf`;
  * graphics sources: `.xcf .blend .ai .kra`...
* The extension list is in `Util.MediaKinds`.
* Cached thumbnails (`cache`, `thumbnails` and `thumbs` folders) are **always saved** (about 34 MB here).
  * MediaMaster does **not** regenerate them: without them, every channel's preview stays empty.
  * This was found in a real test on 13/12/2026, which showed 180 "Failed to get thumbnail" errors.
  * Version 1.1 left them out. Its backups show a warning, and for those you must copy the library's `cache` folder by hand.
* The manifest still lists every media file with its path, size and date. After a restore the program therefore knows which files are missing, and **Copy missing media...** can fetch them from another folder or disk.

## User guide

`guide\ArKaosBackup_Guide.html` is the user guide: backup, launch, restore, the video outputs dialog, problems and solutions, and the **manual migration of a show without ArKaosBackup**.

* `build.ps1` inlines its images (`src="../docs/*.png"`) and embeds it in the exe as the resource `ArKaosBackup.Guide.html`.
* With **Put this program inside the zip**, the backup writes it into the zip as `ArKaosBackup Guide.html`, next to the exe. It opens in any browser and prints well.
* To change it, edit the HTML and rebuild.
* [`guide/ArKaosBackup_Guide.md`](guide/ArKaosBackup_Guide.md) is the same guide in Markdown, to read in the repository. It is not built into the exe: when you change the HTML, change it too.

## Analysis of 27/11/2026

The report on why the show lost its channel outputs after moving to the other PC (in Italian), with a timeline that marks what is certain and what is probable: [`analisi-27-11-2026-migrazione-altro-PC.md`](analisi-27-11-2026-migrazione-altro-PC.md), also as [HTML](analisi-27-11-2026-migrazione-altro-PC.html).

## Launching a show from the extracted zip (*Launch show* tab)

![Launch show tab](docs/gui_launch.png)

With **Put this program inside the zip**, the zip holds `ArKaosBackup.exe`. On any PC:

1. Extract the **whole** zip into a folder, for example `D:\Shows\MyShow`.
2. Run `ArKaosBackup.exe` from that folder. It opens the **Launch show** tab on it.
3. Press **Launch MediaMaster**.

The program then:

* **uses the folder as the library, without copying it**: MediaMaster works directly on `D:\Shows\MyShow\library`;
* **starts the matching MediaMaster version.** The backup records the version that last opened the show (from MediaMaster's log, e.g. 6.1.1). The program looks for it among the installed versions and preselects it. A different version needs a confirmation, with *No* as the default answer.
* adapts in place the absolute paths inside the extracted files (old library path, `documents`, external files). If the folder is moved later, the next launch adapts them again.
* opens the **video outputs** dialog and writes the choice into the extracted `VideoMapper\Mapping.xml`;
* switches the MediaMaster preferences of this user to the extracted library. This is the only file outside the folder that it changes, and it keeps a copy in `_launcher\PreLaunch_*` first.
* with **When MediaMaster closes, switch it back...** (on by default), waits for MediaMaster to close. It then points the preferences back to the library used before. **Switch back now** does the same later, for example if the window was closed.

Notes:

* A **data-only** backup has no media files. The tab shows how many are missing, and **Copy missing media...** copies them into the show folder from another folder or disk. A backup **with media files** is ready to launch as soon as it is extracted.
* MediaMaster must be closed when you launch: it writes its preferences on exit and would undo the switch.
* MediaMaster writes into the show folder while running (cue lists, patch, cache), so the folder must be writable.
* If MediaMaster never ran for this user, the show's own preferences (audio, Art-Net...) are installed, pointed at the folder.

From the command line: `ArKaosBackup.exe /launch [<folder>] [/mediamaster <version|exe>] [/outputs ...] [/wait]` and `ArKaosBackup.exe /switchback [<folder>]`.
### Real launcher test (13/12/2026, MediaMaster 6.1.1 Pro, Theater mode)

![MediaMaster launched on the extracted folder](docs/mediamaster_launcher.png)

1. Made a data-only backup with the program inside: 77.6 MB.
2. Extracted it to `test\launch\Extracted Show` and copied the 997 media files into it with **Copy missing media...**.
3. Ran the extracted `ArKaosBackup.exe /launch /outputs ...=none /wait` and chose *Try MediaMaster Pro in Theater mode*.

Results:

* The launcher picked `MediaMaster 6.1.1`, the version recorded in the backup.
* MediaMaster's log shows `Media Library path: ...\Extracted Show\library`. No copy of the library was made anywhere.
* Patch 1/119 showed the same visuals and layer outputs as the original, every channel had its preview, and there were 0 thumbnail errors.
* While it ran, MediaMaster wrote 7 files, all inside the extracted folder. The original library had 0 changed files.
* When MediaMaster closed, the launcher switched the preferences back. After the next MediaMaster start, the preferences file is **byte-for-byte identical** to the one before the test.
  * The switch-back leaves the old path as unused bytes in the file. MediaMaster rewrites the file cleanly at its next start.
* The launcher never touches the registry. The only registry values that changed are the two demo/activation values that MediaMaster itself rewrites at every start.
A second test was run from the window:

1. Double-clicked the extracted `ArKaosBackup.exe`. It opened the **Launch show** tab on its own folder.
2. Pressed **Launch MediaMaster**. The **VideoMapper video outputs** dialog appeared before MediaMaster started.
   * It listed the two outputs of the show with their surfaces, and this PC's monitor.
   * It proposed *(no output)* for both, because neither matches a monitor here.
3. Pressed **Apply and continue**. MediaMaster opened on the extracted folder with every channel's content.
   * `Mapping.xml` stayed unchanged, because the outputs were already without a monitor.
4. Closed MediaMaster. The window switched the preferences back by itself.

*Cancel the launch* closes the dialog without starting anything and without changing anything.

![Outputs dialog before a launch](docs/gui_outputs_launch.png)
## What it saves

| Part | Where | Contents |
|---|---|---|
| `library/` | the MediaMaster library: the one named in the preferences, or the one you choose | channel patch (`SimpleModeShow\PatchFile_*.mmtc`), presets, cue lists, `LibraryState.mlsn`, `dmx_patch`, **VideoMapper** (`VideoMapper\Mapping.xml`, `Outputs.xml`, geometry, soft edge), texts, masks |
| `documents/` | `Documents\ArKaos` | other libraries (for example from older versions), VideoMapper `.vmp` projects, controller templates |
| `roaming/` | `AppData\Roaming\ArKaos*` | **`MediaMasterPreferences.prefs`** (library path, audio device, Art-Net, render control), settings, logs |
| `local/` | `AppData\Local\ArKaos*` | MediaHub cache and settings |
| `registry.xml` | `HKCU\Software\ArKaos` | VideoMapper, KlingNet and MediaMaster settings, activation data |
| `external/` | anywhere | files outside these folders that the data references by absolute path (e.g. a VideoMapper test image) |
| `manifest.xml` | | origin, versions, every file with its SHA-256, and the media files that are not included |

## VideoMapper video outputs

![Video outputs dialog](docs/gui_outputs.png)

In `VideoMapper\Mapping.xml`, every output is tied to the **physical monitor** it was configured on.

* The link is the `ADAPTER_OUTPUT_ID` attribute: the monitor's registry key, `...\Class\{4d36e96e-...}\00NN`.
* On another PC, or after changing cables, those keys no longer match. VideoMapper then shows the outputs as disconnected or drops them.

Before the restore, the program opens a **VideoMapper video outputs** dialog:

* At the top: the outputs of this PC, with their monitor names. **Identify displays** shows a big number on every screen.
* One row per output found in the backup, with the surfaces that use it. For each one you choose:
  * an output of this PC;
  * **(no output)**: the surfaces, geometry and masks stay intact, but the output stays disconnected until you assign it in VideoMapper;
  * **(keep unchanged)**: no change, which is right on the same machine with the same cabling.

How the dialog fills in the choices and checks them:

* For the restored library it proposes the same monitor if it is still present, otherwise a monitor with the same name.
* Other libraries default to unchanged.
* It refuses two backup outputs assigned to the same screen.
* It rewrites only `ADAPTER_OUTPUT_ID` and the matching `SCREEN_ARRANGEMENT` uid, in a single pass, so swaps work. Everything else in the file stays byte-for-byte identical.

To skip the dialog, untick **Choose which video output...**. The file is then left as it is.

## MediaMaster version check

The backup records the installed MediaMaster versions and the one that last opened the show (from its log). If this PC has a different version, or none, a **warning** appears in three places:

* in the backup summary;
* in a confirmation dialog before the restore, where the default answer is *No*;
* in the restore log.

Different versions may not read shows, presets and effects correctly.

## Absolute paths in ArKaos files (analysis of 13/12/2026)

Almost everything is **relative to the library**: patch, cues, `LibraryState.mlsn` and VideoMapper surfaces. Absolute paths appear only in a few places:

* `MediaMasterPreferences.prefs` holds the **library path**. The file is binary (FlatBuffers), and the program rewrites the path to the new location.
* `ArKaos MediaMaster 4\..._preferences.xml` holds `LIBRARYROOTFOLDER`, which is adapted.
* `VideoMapper\Mapping.xml` may hold a test image path. That image is included in `external/`.
* The registry key `HKCU\Software\ArKaos\VideoMapper` holds source folders, which are adapted.
* Logs: left unchanged.

**Licence.** The dongle or `.aks` file is not part of the data. The activation values in the registry are restored only on the same machine, unless you choose otherwise.

## Usage

### Backup (*Backup* tab)

1. Close MediaMaster and VideoMapper.
2. Check the proposed library.
3. Tick the options you want: **media files**, **program inside the zip**.
4. Choose the file and press **Create backup**.

The program then re-reads the whole backup to verify it.

### Restore (*Restore* tab)

![Restore tab](docs/gui_restore.png)

To open a backup, do one of these:

* drag the `.zip` onto `ArKaosBackup.exe`;
* use **Browse...**.

Then:

1. Check the summary. A version warning, if any, appears at the top.
2. Choose where the library goes.
3. Press **Restore**. The program then:
   1. warns if the MediaMaster version is different;
   2. opens the **video outputs** dialog;
   3. verifies the backup integrity;
   4. writes a **safety backup** of the current state (`PreRestore_*.zip`, plus `PreRestore_*_media` for media files it replaces) and a log in the chosen folder;
   5. writes the files and adapts paths: library, Documents, AppData, user profile;
   6. updates the preferences, so MediaMaster opens the restored library;
   7. if the option is on, moves out of the library any data file that is not in the backup;
   8. lists what to check.

   Media files that are already present and identical are not rewritten.
4. For a data-only backup, use **Copy missing media...** and choose the old library or a disk. Files are matched by path, or by name and size.

### Real test (13/12/2026, MediaMaster 6.1.1 Pro, Theater mode)

![MediaMaster after the restore](docs/mediamaster_after_restore.png)

**Steps**

1. Made a data-only backup.
2. Restored it into a library in a different folder: `C:\Claude\...\RealTest2\Library v6`.
3. Set both VideoMapper outputs to "no output".
4. Ran **Copy missing media...** from the original library, which copied 997 files.
5. Started MediaMaster and chose *Try MediaMaster Pro in Theater mode*.

**Results**

* MediaMaster opened the relocated library: the log names it, and the original library was not touched.
* Patch 1/119 loaded with the same visuals, positions, mixing and layer outputs.
* Every channel showed its preview, and the log had no thumbnail errors.
* `PatchFile_0.mmtc` was rewritten at startup, and it is byte-for-byte identical to the original.
* VideoMapper kept all 88 surface entries, and its outputs stayed disconnected as chosen.
* On exit, MediaMaster rewrites `CueLists.xml`, `TimeCodeLibrary.xml`, `Settings.mmtm`, the DMX preferences and its cache. It does not rewrite `Mapping.xml`.

### Rules the program cannot enforce

* Use the same MediaMaster version on both machines.
* The user who runs the show must be able to write to the library.
* At the first start after a restore, check the layer outputs.

### Command line

```
ArKaosBackup.exe /backup  <file.zip> [/library <dir>] [/media] [/program] [/oldversions] [/noverify] [/force] [/log <file>]
ArKaosBackup.exe /restore [<file>] [/library <dir>] [/safetydir <dir>] [/licence] [/nomirror] [/force]
                 [/outputs auto | ID=n,ID=none,ID=keep,...] [/log <file>]
ArKaosBackup.exe /copymedia [<file>] [/library <dir>] /from <dir> [/log <file>]
ArKaosBackup.exe /inspect [<file>]
ArKaosBackup.exe /videomapper [<file>]
ArKaosBackup.exe /launch [<folder>] [/mediamaster <version|exe>] [/outputs ...] [/wait] [/log <file>]
ArKaosBackup.exe /switchback [<folder>]
```

**`<file>`.** You can omit it in two cases:

* exactly one backup `.zip` sits in the program's folder.

**`<folder>`** (an extracted backup) can be omitted when the program runs from that folder.

**`/outputs`.** It is applied to the VideoMapper outputs found in the backup. Without it, the outputs are left unchanged.

* `auto` assigns the same monitor, or a monitor with the same name, and otherwise leaves the output unchanged.
* `ID=n` uses the n-th display of this PC, or a 4-digit monitor key such as `0021`.
* `ID=none` leaves the output with no display.
* `ID=keep` leaves the output unchanged.
* `/videomapper` lists the IDs and the displays.

**Exit codes:** 0 = ok, 1 = error, 2 = completed with warnings.

**Window options:**

* a backup file, or an extracted backup folder, as the only argument;
* `/restoretab`, `/launchtab`;
* `/sandbox <dir> /user <name>`.

**Safe test.** Add `/sandbox <dir> /user <name>`, also when opening the window. The restore then fakes a user inside `<dir>` and writes to `HKCU\Software\ArKaosBackupSandbox`, so no real data is touched.

## Editing and building with VS Code

* Open the `ArKaosBackup` folder in VS Code.
* `Ctrl+Shift+B` runs the **Build ArKaosBackup.exe** task (`build.ps1`). It uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), so **nothing needs installing**.
* *Terminal > Run Task* has the other tasks: run normally, or run in the sandbox.
* That compiler only supports **C# 5**. Do not use `$"..."`, `?.`, `nameof`, expression-bodied members or auto-property initializers. Errors show in the *Problems* panel.
* IntelliSense is optional: install the C# extension and the .NET SDK, which use `ArKaosBackup.csproj`. With the SDK, `dotnet build` also works, but the official exe is the one `build.ps1` builds.

| File | Contents |
|---|---|
| `src\Program.cs` | startup, command line, show-folder detection |
| `src\MainForm.cs` | main window (WinForms, no designer) |
| `src\OutputMapDialog.cs` | VideoMapper video outputs dialog |
| `src\VideoOutputs.cs` | this PC's displays (EDID names), reading and rewriting `Mapping.xml` outputs |
| `src\BackupEngine.cs` | creating and verifying backups, program inside the zip |
| `src\Launcher.cs` | launching MediaMaster on an extracted backup folder, switching back |
| `src\RestoreEngine.cs` | restore, safety backup, version check, media copy |
| `src\PathMapper.cs` | path adaptation in text files |
| `src\PrefsFile.cs` | reading and rewriting the library path in the preferences (FlatBuffers) |
| `src\RegistryIO.cs` | registry |
| `src\Locator.cs` | finding libraries, preferences, installed MediaMaster executables and the version that last ran |
| `src\Manifest.cs` | `manifest.xml` |
| `src\Util.cs` | extension lists (media, text), ArKaos processes, shared helpers |
