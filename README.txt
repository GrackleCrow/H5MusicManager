Heat 5 Music Manager  (version 1.9)
=================================

VERSION 1.9 - 22 December 2026
 - "Check for updates" (top right): asks GitHub for the newest release (github.com/GrackleCrow/H5MusicManager). If there is a
   newer one, it offers to open its download page in your browser; nothing is downloaded or installed by itself. It only goes
   online when you press the button, and sends nothing about you or your songs.
 - The program is now open source on GitHub (MIT licence), and new versions are published there.

VERSION 1.8 - 21 December 2026
 - Large album covers in the game's "now playing" drop-down: the cover fills the whole height of the box, and the song and artist
   names move over to fit. Songs without a cover keep Heat 5's small music note.
 - Comes with H5 Audio 1.2. Open this program once and pick your game: it updates the plugin.

VERSION 1.7 - 19 December 2026
 - Album covers: for your own songs, the game's "now playing" drop-down shows the album cover instead of the music note.
   The cover comes from the song file itself (mp3, flac, ogg, opus) or from a cover.jpg / folder.jpg next to it when you add
   the song. Songs you added before get theirs the next time you open this program. "Cover..." picks a picture of your own for
   the selected song, or takes its cover away. Covers are saved in H5TrackLoader\music\covers (512 px, drawn smoothly in the
   drop-down, also on 4K screens).
 - Heat 5's own songs get album covers too. Heat 5 has none, so they come with this program (the heat5_covers folder) and are
   copied into your game when the program sets it up. Nothing is downloaded. "Cover..." also works for Heat 5's songs.
 - "Find covers + albums" looks up the songs that still have no cover or no album name (yours, Heat 5's and an installed mod
   pack's) online: Apple's iTunes, else MusicBrainz. It asks first, sends only each song's artist and title, and is the only
   thing in the program that goes online (besides "Check for updates", 1.9). Covers for NASCAR Heat Ultra's songs are saved in H5TrackLoader\music\covers\ultra
   and show in the drop-down too.
   Album names go into your songs (press Save) or, for the others, into H5TrackLoader\music\covers\albums.txt. Heat 5's own
   songs come with their album names, like their covers. The game itself doesn't show albums; they are for the list.
 - A new look: dark theme, each song's cover in the list, a big cover of the selected song, and sharp on high-DPI screens.
 - Comes with H5 Audio 1.1 (the plugin that shows the covers). Open this program once and pick your game: it updates the plugin.

VERSION 1.6.1 - 15 December 2026
 - Fixed: the H5 Audio plugin could stop NASCAR Heat 5 from starting on a normal H5 Core install. Open this program once and pick
   your game: it replaces the old plugin by itself. Your songs and spotters are kept.

VERSION 1.6 - 14 December 2026  (follows the H5 Core modder's guide)
 - Your songs now play through the H5 Audio plugin, an H5 Core plugin (H5Audio.dll). The program puts it in
   <game>\Mods\H5 Audio, and H5 Core puts it in place when the game starts. "Switch off H5 Audio" switches it off the H5 Core way
   (Mods\_H5 Audio).
 - The program no longer installs its own mod loader (the audio add-on: winhttp.dll, doorstop_config.ini, H5AudioLoader) and no
   longer comes with a track loader: H5 Core is the only mod loader, and one mod can't knock out another's loader any more.
 - Needs H5 Core in the game (NH5 Mod Manager > Mods Folder > Install H5 Core, or the H5 Core Standalone installer).
 - Already using the old audio add-on? It keeps working. To move over: "Remove audio add-on" (your songs are kept), install
   H5 Core, open this program again - it adds the plugin and moves your songs to H5TrackLoader\music.

VERSION 1.5 - 12 December 2026
 - Works with H5 Core (the universal mod loader). The program now finds the track loader H5 Core really runs (the newest one of
   your mods in <game>\Mods) and plays your songs through it. Before, it called H5 Core's starter file "an older loader" and
   "Update H5 Track Loader" put an old loader over it, which stopped H5 Core and every mod in Mods.
 - With H5 Core, "Update H5 Track Loader" (only offered when none of your mods has a new enough loader) puts the loader in
   <game>\Mods\H5TrackLoader_Audio. Nothing in the game folder is changed; H5 Core runs it at the next start.
 - Comes with the newest H5 Track Loader (build 2026.1212.2024.13).
 - Games without H5 Core work as before.

Put your own songs into NASCAR Heat 5's music rotation, replace any of Heat 5's songs, and switch songs off - Heat 5's own and those an
installed mod pack added. The now-playing drop-down in the game shows each song's artist and title.

WORKS   With H5 Core (the universal mod loader). If the track loader H5 Core runs already plays songs (it has the
        ExtraMusic module), nothing is installed. Otherwise the program puts the H5 Audio plugin in <game>\Mods\H5 Audio by
        itself and tells you; H5 Core puts it in place at the next game start. The same plugin plays the
        Heat 5 Spotter Manager's spotters.
        No H5 Core yet: install it first (NH5 Mod Manager > Mods Folder > Install H5 Core, or the H5 Core Standalone installer).
        Linux / Steam Deck: Steam must load H5 Core - Heat 5 > Properties > Launch Options:  WINEDLLOVERRIDES="winhttp=n,b" %command%
        (the program checks this). Windows needs nothing else.

START   Windows: double-click Heat5MusicManager.exe (.NET Framework 4, already part of Windows 10 / 11).
        Linux / Steam Deck: ./Heat5MusicManager.sh (needs Mono: pacman -S mono / apt install mono-complete / dnf install mono-complete).

USE     - The game folder is found through Steam; "Game folder..." picks another one.
        - "Add songs..." copies mp3 / ogg / wav / flac / aiff files into the game's music folder (see FILES) and reads artist, title
          and album from the file's tags (or "Artist - Title" in the file name). Edit them below the list.
        - "Use": "Add to the rotation", or "Replace: <a Heat 5 song>" - your song plays in that song's place.
        - The tick box in front of a song switches it on / off. "Heat 5 / mod songs on" switches all of theirs at once.
        - "Save". The game reads the list when it starts: close and restart NASCAR Heat 5 after saving.
        - "Remove" deletes your song's copy from the game folder (your original file stays where it was).

FILES   <NASCAR Heat 5>\H5TrackLoader\music\   (the old audio add-on used <NASCAR Heat 5>\H5AudioLoader\music\)
          music.txt        your songs: on|file|artist|title|album|add  or  ...|replace:<Heat 5 song title>
          off.txt          switched-off songs
          heat5_songs.txt  Heat 5's own songs (the loader writes it at game start)
        Nothing of the game itself is changed. If every song is switched off, Heat 5 plays its own.

AI      Written with AI assistance (Anthropic's Claude, in Claude Code) under the owner's direction.

Source: MusicManager.cs (build.sh: Mono's csc, Windows Forms); the H5 Audio plugin: plugin_src\ (build.sh). Open source under
the MIT licence (LICENSE): https://github.com/GrackleCrow/H5MusicManager  License of Harmony (MIT), which the plugin uses
through H5 Core: plugin\licenses.  H5 Core and help: NASCAR Heat Modding Discord, https://discord.gg/nascar-heat-5-modding-1543811899009794070