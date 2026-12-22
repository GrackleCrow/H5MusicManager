# Heat 5 Music Manager

Put your own songs into NASCAR Heat 5's music rotation, replace any of Heat 5's songs, and switch songs off: Heat 5's own songs and
those an installed mod pack added. The game's "now playing" drop-down shows each song's artist, title and album cover.

Nothing in the game itself is changed. The songs play through **H5 Audio**, an H5 Core plugin that comes with the program.

## What's new in 1.9

- **Check for updates** (top right) asks GitHub for the newest release. If there is a newer one, it offers to open its download
  page in your browser. Nothing is downloaded or installed by itself, and it only goes online when you press the button.
- Now open source here on GitHub, where new versions are published.

## Install

You need NASCAR Heat 5 on PC and **H5 Core**, the mod loader that starts the plugin. H5 Core is a separate mod and isn't included:
get it from the [NASCAR Heat Modding Discord](https://discord.gg/nascar-heat-5-modding-1543811899009794070).

1. Download `Heat5MusicManager_V1.9.zip` from the [releases page](https://github.com/GrackleCrow/H5MusicManager/releases) and
   unpack it anywhere.
2. Start it:
   - **Windows:** double-click `Heat5MusicManager.exe` (.NET Framework 4.5, already part of Windows 10 / 11).
   - **Linux / Steam Deck:** `./Heat5MusicManager.sh`. It needs Mono (`pacman -S mono`, `apt install mono-complete` or
     `dnf install mono-complete`). Steam must also load H5 Core: Heat 5 > Properties > Launch Options:
     `WINEDLLOVERRIDES="winhttp=n,b" %command%` (the program checks this).
3. The game folder is found through Steam ("Game folder..." picks another one). The program puts the H5 Audio plugin in
   `<game>\Mods\H5 Audio` and tells you; H5 Core puts it in place at the next game start.

To update, press **Check for updates** (or watch the releases page), unpack the new version over the old one and open it once:
it updates the plugin by itself. Your songs are kept.

## Use

- **+ Add songs...** copies mp3 / ogg / wav / flac / aiff files into the game's music folder and reads artist, title and album from
  the tags of mp3, flac and ogg / opus files (otherwise from "Artist - Title" in the file name). Edit them below the list.
- **Use:** "Add to the rotation", or "Replace: <a Heat 5 song>" to play your song in that song's place.
- The tick box in front of a song switches it on or off. "Heat 5 / mod songs on" switches all of theirs at once.
- **Cover...** picks a picture for the selected song, or takes its cover away. A song's cover comes from the file itself
  (mp3, flac, ogg, opus) or from a picture next to it (`cover`, `folder`, `front`, `album` or `albumart`, as .jpg or .png).
- **Find covers + albums** looks up songs that still have no cover or album name online (Apple's iTunes, else MusicBrainz and its Cover Art Archive).
  It asks first and sends only each song's artist and title.
- **Save**, then restart NASCAR Heat 5: the game reads the list when it starts.
- **Remove** deletes your song's copy from the game folder. Your original file stays where it was.

Files, in `<NASCAR Heat 5>\H5TrackLoader\music\`:

| File | What it holds |
|---|---|
| `music.txt` | your songs, one a line (see below) |
| `off.txt` | switched-off songs |
| `heat5_songs.txt` | Heat 5's own songs (the plugin writes it at game start) |
| `covers\` | the covers (up to 512 px) and `albums.txt` |

A line of `music.txt`: `on|file|artist|title|album|add`, or `...|replace:<Heat 5 song title>` to replace that song.

If every song is switched off, Heat 5 plays its own.

The program only goes online when you press **Find covers + albums** or **Check for updates**.

Heat 5's own songs have no covers in the game. The download includes covers for them (`heat5_covers`); the cover pictures belong to
their artists and labels and aren't part of this repository.

## Build

On Linux with Mono:

```bash
./build.sh               # Heat5MusicManager.exe
plugin_src/build.sh      # H5Audio.dll: needs the game and H5 Core installed; set GAME if it isn't in the default Steam library
```

The program is built against the .NET Framework 4.5 reference assemblies (`/usr/lib/mono/4.5-api`), so it runs on Windows as it is.

## Licence

By GrackleCrow, under the [MIT licence](LICENSE). The plugin uses Harmony (MIT, `plugin/licenses`) through H5 Core.
Written with AI assistance (Anthropic's Claude, in Claude Code) under the owner's direction.

This is a fan project. It isn't affiliated with or endorsed by NASCAR or the makers of NASCAR Heat 5.
