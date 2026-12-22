// Heat 5 Music Manager - put your own songs into NASCAR Heat 5's music rotation (Windows: double-click; Linux: mono Heat5MusicManager.exe).
// Songs can be added to the rotation or replace one of Heat 5's, and any song can be switched off.
//
// It edits files the H5 Track Loader's ExtraMusic module reads at game start, in <game>/H5TrackLoader/music (or, on a game with no other
// mods, the H5 Audio Loader add-on this program installs: <game>/H5AudioLoader/music):
//   music.txt   your songs: on|file|artist|title|album|add  or  ...|replace:<Heat 5 song title>
//   off.txt     songs switched off: heat5:<title> (Heat 5's own) / ultra:<file> (songs an installed mod pack added)
//   <files>     your songs, copied here (mp3 / ogg / wav / flac / aiff - FMOD plays them as they are)
//   covers\<file>.png  album covers (1.7): the H5 Audio plugin shows them in the game's "now playing" popup instead of the music note
//   covers\heat5\<artist> - <title>.png  covers for Heat 5's own songs (1.7), copied from heat5_covers next to this program
// Heat 5's own song list comes from music/heat5_songs.txt (the loader writes it at game start) or, before that, from the game's
// FMOD Music Bank.bank. Nothing of the game itself is changed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Heat 5 Music Manager")]
[assembly: System.Reflection.AssemblyVersion("1.9.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.9.0.0")]

namespace Heat5MusicManager
{
	public class Song
	{
		public string Kind;        // heat5 / ultra / user
		public string File;        // user / ultra: file name; heat5: ""
		public string Artist = "", Title = "", Album = "";
		public bool On = true;
		public string Replaces;    // user songs: Heat 5 title it replaces, null = added
		public string Key { get { return Kind == "heat5" ? "heat5:" + Title : Kind == "ultra" ? "ultra:" + File : "user:" + File; } }
		public string Source { get { return Kind == "heat5" ? "Heat 5" : Kind == "ultra" ? "Installed mod" : "Yours"; } }
	}

	public static class Game
	{
		public static bool IsWindows { get { return Path.DirectorySeparatorChar == '\\'; } }

		static string Settings
		{
			get
			{
				string d = IsWindows ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
					: (Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? ".", ".config"));
				return Path.Combine(Path.Combine(d, "Heat5MusicManager"), "game_folder.txt");
			}
		}

		public static bool IsGame(string d)
		{
			return !string.IsNullOrEmpty(d) && System.IO.File.Exists(Path.Combine(d, "NASCARHeat5.exe"));
		}

		public static string Remembered()
		{
			try { string d = System.IO.File.ReadAllText(Settings).Trim(); return IsGame(d) ? d : null; } catch { return null; }
		}

		// game folders whose music add-on you removed yourself: not installed again automatically at start-up
		static string RemovedFile { get { return Path.Combine(Path.GetDirectoryName(Settings), "addon_removed.txt"); } }

		public static bool AddonRemovedByUser(string game)
		{
			try { return System.IO.File.ReadAllLines(RemovedFile).Any(l => string.Equals(l.Trim(), Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase)); }
			catch { return false; }
		}

		public static void SetAddonRemovedByUser(string game, bool removed)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(RemovedFile));
				var l = System.IO.File.Exists(RemovedFile) ? System.IO.File.ReadAllLines(RemovedFile).ToList() : new List<string>();
				l.RemoveAll(x => string.Equals(x.Trim(), Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase));
				if (removed) l.Add(Path.GetFullPath(game));
				System.IO.File.WriteAllLines(RemovedFile, l.ToArray());
			}
			catch { }
		}

		// start-up: a game with no mod loader at all gets the music add-on, unless you removed it from that game yourself
		public static bool ShouldAutoInstall(string game)
		{
			return false;   // 2026-12-14 H5 Core guide: this program no longer sets up a mod loader itself
		}

		public static void Remember(string d)
		{
			try { Directory.CreateDirectory(Path.GetDirectoryName(Settings)); System.IO.File.WriteAllText(Settings, d); } catch { }
		}

		// Steam libraries: Windows registry / default paths, Linux ~/.local/share/Steam, ~/.steam/steam, Flatpak; + libraryfolders.vdf
		public static string Find()
		{
			var steams = new List<string>();
			if (IsWindows)
			{
				try
				{
					object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
					if (v != null) steams.Add(((string)v).Replace('/', '\\'));
				}
				catch { }
				steams.Add(@"C:\Program Files (x86)\Steam");
				steams.Add(@"C:\Program Files\Steam");
			}
			else
			{
				string h = Environment.GetEnvironmentVariable("HOME") ?? "";
				steams.Add(Path.Combine(h, ".local/share/Steam"));
				steams.Add(Path.Combine(h, ".steam/steam"));
				steams.Add(Path.Combine(h, ".var/app/com.valvesoftware.Steam/.local/share/Steam"));
			}
			var libs = new List<string>();
			foreach (string s in steams)
			{
				libs.Add(s);
				string vdf = Path.Combine(Path.Combine(s, "steamapps"), "libraryfolders.vdf");
				if (!System.IO.File.Exists(vdf)) continue;
				foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
					libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
			}
			foreach (string l in libs)
			{
				string d = Path.Combine(Path.Combine(Path.Combine(l, "steamapps"), "common"), "NASCAR Heat 5");
				if (IsGame(d)) return d;
			}
			return null;
		}

		public enum Mode { TrackLoader, OldTrackLoader, Addon, OldAddon, None, Foreign, Plugin, NeedsPlugin }

		// the add-on (2026-12-04: H5 Audio Loader = music + spotters, shared with the Heat 5 Spotter Manager; H5 Music Loader = the older music-only one)
		public const string ADDON = "H5AudioLoader", OLD_ADDON = "H5MusicLoader";

		static bool HasBytes(string file, string text)
		{
			if (!System.IO.File.Exists(file)) return false;
			byte[] b = System.IO.File.ReadAllBytes(file), n = Encoding.ASCII.GetBytes(text);
			for (int i = 0; i + n.Length <= b.Length; i++)
			{
				int k = 0;
				while (k < n.Length && b[i + k] == n[k]) k++;
				if (k == n.Length) return true;
			}
			return false;
		}

		public static string DoorstopTarget(string game)
		{
			string ini = Path.Combine(game, "doorstop_config.ini");
			if (!System.IO.File.Exists(ini)) return null;
			foreach (string l in System.IO.File.ReadAllLines(ini))
				if (l.Trim().StartsWith("target_assembly", StringComparison.OrdinalIgnoreCase) && l.Contains("="))
					return l.Substring(l.IndexOf('=') + 1).Trim();
			return "";
		}

		// 2026-12-12 H5 Core (the universal mod loader): with H5 Core, H5TrackLoader\H5TrackLoader.dll is H5 Core's starter
		// (file version 60000.x) and the track loader that really runs is the NEWEST of H5TrackLoader\H5TrackLoader.Main.dll and the loader of
		// every switched-on mod in <game>\Mods (a folder starting with _ is off). Before, this program called the starter "an older loader", and
		// "Update H5 Track Loader" put an old loader over it, which stopped H5 Core. An update now goes into <game>\Mods\H5TrackLoader_Audio.
		public const string CORE_MOD = "H5TrackLoader_Audio";
		static Version FileVer(string f)
		{
			try { return System.IO.File.Exists(f) ? new Version(System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileVersion) : null; }
			catch (Exception) { return null; }
		}
		public static bool IsCore(string game)
		{
			string d = Path.Combine(game, "H5TrackLoader");
			Version v = FileVer(Path.Combine(d, "H5TrackLoader.dll"));
			return System.IO.File.Exists(Path.Combine(d, "H5TrackLoader.Main.dll")) || (v != null && v.Major >= 60000);
		}
		// the track loader that runs at game start (null: H5 Core with no track loader at all)
		public static string RunningLoader(string game)
		{
			string d = Path.Combine(game, "H5TrackLoader");
			if (!IsCore(game)) return Path.Combine(d, "H5TrackLoader.dll");
			List<string> c = new List<string> { Path.Combine(d, "H5TrackLoader.Main.dll") };
			string mods = Path.Combine(game, "Mods");
			if (Directory.Exists(mods))
				foreach (string m in Directory.GetDirectories(mods))
				{
					if (Path.GetFileName(m).StartsWith("_")) continue;
					c.Add(Path.Combine(Path.Combine(m, "H5TrackLoader"), "H5TrackLoader.dll"));
					c.Add(Path.Combine(Path.Combine(Path.Combine(m, "files"), "H5TrackLoader"), "H5TrackLoader.dll"));
				}
			string best = null; Version bv = null;
			foreach (string f in c)
			{
				Version v = FileVer(f);
				if (v == null || v.Major >= 60000) continue;
				if (bv == null || v > bv) { bv = v; best = f; }
			}
			return best;
		}

		// which loader starts with the game: the H5 Track Loader (the SRX Late Model's loader starts it too), the audio add-on (H5 Audio
		// Loader, or the older H5 Music Loader), none (a base game), or another mod loader's Doorstop
		public static Mode Detect(string game)
		{
			string target = DoorstopTarget(game) ?? "";
			bool winhttp = System.IO.File.Exists(Path.Combine(game, "winhttp.dll"));
			string tl = RunningLoader(game) ?? "";
			if (target.IndexOf("H5TrackLoader", StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf("H5LateModel", StringComparison.OrdinalIgnoreCase) >= 0)
				{
				if (HasBytes(tl, "ExtraMusic")) return Mode.TrackLoader;
				if (IsCore(game)) return PluginInstalled(game) ? Mode.Plugin : Mode.NeedsPlugin;
				return Mode.OldTrackLoader;
			}
			if (target.IndexOf(ADDON, StringComparison.OrdinalIgnoreCase) >= 0 && System.IO.File.Exists(Path.Combine(Path.Combine(game, ADDON), ADDON + ".dll")))
				return Mode.Addon;
			if (target.IndexOf(OLD_ADDON, StringComparison.OrdinalIgnoreCase) >= 0 && System.IO.File.Exists(Path.Combine(Path.Combine(game, OLD_ADDON), OLD_ADDON + ".dll")))
				return Mode.OldAddon;
			if (winhttp || target != "") return Mode.Foreign;
			return Mode.None;
		}

		public static string MusicDir(string game)
		{
			Mode m = Detect(game);
			string loader = m == Mode.TrackLoader || m == Mode.OldTrackLoader || m == Mode.Plugin || m == Mode.NeedsPlugin ? "H5TrackLoader" : m == Mode.OldAddon ? OLD_ADDON : ADDON;
			return Path.Combine(Path.Combine(game, loader), "music");
		}

		// 2026-12-14 H5 Core modder's guide: a mod never sets up Doorstop itself and never ships a
		// track loader. The music and spotters now come as an H5 Core plugin (H5Audio.dll, from plugin\ next to this program) that goes into
		// <game>\Mods\H5 Audio\H5TrackLoader\plugins - H5 Core puts it in place at the next game start. It reads H5TrackLoader\music and
		// H5TrackLoader\spotters, the folders the track loader's own modules use, and stays off when the running loader plays them itself.
		public const string PLUGIN_MOD = "H5 Audio";
		static string PluginSrc { get { return Path.Combine(Path.Combine(Path.GetDirectoryName(typeof(Game).Assembly.Location), "plugin"), "H5Audio.dll"); } }
		public static bool PluginAvailable { get { return System.IO.File.Exists(PluginSrc); } }
		static string PluginDst(string game, string mod) { return Path.Combine(Path.Combine(Path.Combine(Path.Combine(Path.Combine(game, "Mods"), mod), "H5TrackLoader"), "plugins"), "H5Audio.dll"); }
		public static bool PluginInstalled(string game)
		{
			return System.IO.File.Exists(PluginDst(game, PLUGIN_MOD)) || System.IO.File.Exists(Path.Combine(Path.Combine(Path.Combine(game, "H5TrackLoader"), "plugins"), "H5Audio.dll"));
		}
		// 2026-12-15: an H5 Audio older than the one next to this program is replaced, switched on or off (1.0.0 could stop the game from starting)
		public static bool UpdatePlugin(string game)
		{
			if (!PluginAvailable) return false;
			bool done = false;
			foreach (string mod in new[] { PLUGIN_MOD, "_" + PLUGIN_MOD })
			{
				string dst = PluginDst(game, mod);
				if (!System.IO.File.Exists(dst) || PluginVersion(dst) >= PluginVersion(PluginSrc)) continue;
				System.IO.File.Copy(PluginSrc, dst, true);
				done = true;
			}
			return done;
		}
		static Version PluginVersion(string f)
		{
			try { return new Version(System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileVersion); } catch (Exception) { return new Version(0, 0); }
		}
		public static void InstallPlugin(string game)
		{
			if (!IsCore(game)) throw new InvalidOperationException("H5 Core is not installed in this game");
			if (!PluginAvailable) throw new InvalidOperationException("plugin\\H5Audio.dll is missing next to this program");
			string off = Path.Combine(Path.Combine(game, "Mods"), "_" + PLUGIN_MOD), on = Path.Combine(Path.Combine(game, "Mods"), PLUGIN_MOD);
			if (Directory.Exists(off) && !Directory.Exists(on)) Directory.Move(off, on);   // switched off earlier: on again
			string dst = PluginDst(game, PLUGIN_MOD);
			Directory.CreateDirectory(Path.GetDirectoryName(dst));
			System.IO.File.Copy(PluginSrc, dst, true);
			if (Sha(dst) != Sha(PluginSrc)) throw new IOException("the copied H5Audio.dll does not match");
		}
		// switched off the H5 Core way: an _ in front of the mod folder; H5 Core takes its files out at the next start
		public static void SwitchOffPlugin(string game)
		{
			string on = Path.Combine(Path.Combine(game, "Mods"), PLUGIN_MOD), off = Path.Combine(Path.Combine(game, "Mods"), "_" + PLUGIN_MOD);
			if (!Directory.Exists(on)) throw new InvalidOperationException("Mods\\" + PLUGIN_MOD + " is not there (the plugin was put in by hand: remove H5TrackLoader\\plugins\\H5Audio.dll yourself)");
			if (Directory.Exists(off)) Directory.Delete(off, true);
			Directory.Move(on, off);
		}

		static string AddonSrc { get { return Path.Combine(Path.GetDirectoryName(typeof(Game).Assembly.Location), "addon"); } }
		public static bool AddonAvailable { get { return System.IO.File.Exists(Path.Combine(Path.Combine(AddonSrc, ADDON), ADDON + ".dll")); } }

		static string Sha(string f)
		{
			using (var s = System.Security.Cryptography.SHA256.Create())
			using (var fs = System.IO.File.OpenRead(f))
				return BitConverter.ToString(s.ComputeHash(fs));
		}




		// the older music-only add-on: its loader files go, its songs move into H5AudioLoader\music
		public static void RemoveOldAddon(string game)
		{
			string w = Path.Combine(game, "winhttp.dll");
			if (System.IO.File.Exists(w)) System.IO.File.Delete(w);
			if ((DoorstopTarget(game) ?? "").IndexOf(OLD_ADDON, StringComparison.OrdinalIgnoreCase) >= 0) System.IO.File.Delete(Path.Combine(game, "doorstop_config.ini"));
			string d = Path.Combine(game, OLD_ADDON);
			foreach (string f in Directory.GetFiles(d)) System.IO.File.Delete(f);
			if (Directory.Exists(Path.Combine(d, "licenses"))) Directory.Delete(Path.Combine(d, "licenses"), true);
			string from = Path.Combine(d, "music"), to = Path.Combine(Path.Combine(game, ADDON), "music");
			if (Directory.Exists(from))
			{
				Directory.CreateDirectory(to);
				foreach (string f in Directory.GetFiles(from)) { string t = Path.Combine(to, Path.GetFileName(f)); if (!System.IO.File.Exists(t)) System.IO.File.Move(f, t); }
				try { Directory.Delete(from, true); } catch { }
			}
			if (Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d);
		}

		// removes it again (only its own files: winhttp.dll identical to the add-on's, a doorstop_config.ini that starts H5AudioLoader);
		// keepData = keep your songs and spotters for later
		public static void RemoveAddon(string game, bool keepData)
		{
			if (Detect(game) != Mode.Addon) throw new InvalidOperationException("the audio add-on is not what starts with this game");
			string w = Path.Combine(game, "winhttp.dll"), ours = Path.Combine(AddonSrc, "winhttp.dll");
			if (System.IO.File.Exists(w) && (!System.IO.File.Exists(ours) || Sha(w) == Sha(ours))) System.IO.File.Delete(w);
			if ((DoorstopTarget(game) ?? "").IndexOf(ADDON, StringComparison.OrdinalIgnoreCase) >= 0) System.IO.File.Delete(Path.Combine(game, "doorstop_config.ini"));
			string d = Path.Combine(game, ADDON);
			foreach (string f in Directory.GetFiles(d)) System.IO.File.Delete(f);
			if (Directory.Exists(Path.Combine(d, "licenses"))) Directory.Delete(Path.Combine(d, "licenses"), true);
			if (!keepData)
				foreach (string sub in new[] { "music", "spotters" })
					if (Directory.Exists(Path.Combine(d, sub))) Directory.Delete(Path.Combine(d, sub), true);
			if (Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d);
		}

		// Linux (Proton): Doorstop's winhttp.dll only loads with WINEDLLOVERRIDES="winhttp=n,b" in Heat 5's Steam launch options.
		// true / false from Steam's localconfig.vdf, null = could not tell
		public const string LaunchOption = "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%";
		public static bool? LinuxLaunchOptionOk(string game)
		{
			if (IsWindows) return true;
			try
			{
				var roots = new List<string>();
				string h = Environment.GetEnvironmentVariable("HOME") ?? "";
				roots.Add(Path.Combine(h, ".local/share/Steam"));
				roots.Add(Path.Combine(h, ".steam/steam"));
				roots.Add(Path.Combine(h, ".var/app/com.valvesoftware.Steam/.local/share/Steam"));
				bool any = false;
				foreach (string r in roots.Distinct())
				{
					string ud = Path.Combine(r, "userdata");
					if (!Directory.Exists(ud)) continue;
					foreach (string u in Directory.GetDirectories(ud))
					{
						string vdf = Path.Combine(Path.Combine(u, "config"), "localconfig.vdf");
						if (!System.IO.File.Exists(vdf)) continue;
						string txt = System.IO.File.ReadAllText(vdf);
						int i = txt.IndexOf("\"1265860\"");
						if (i < 0) continue;
						any = true;
						int end = Math.Min(txt.Length, i + 4000);
						var m = Regex.Match(txt.Substring(i, end - i), "\"LaunchOptions\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"");
						if (m.Success && m.Groups[1].Value.IndexOf("winhttp", StringComparison.OrdinalIgnoreCase) >= 0) return true;
					}
				}
				return any ? (bool?)false : null;
			}
			catch { return null; }
		}
	}

	// artist / title / album from a file's own tags (ID3v2, ID3v1, Ogg Vorbis and FLAC comments), else "Artist - Title" in the name
	public static class Tags
	{
		public static void Read(string path, Song s)
		{
			try
			{
				byte[] b = ReadHead(path, 1 << 20);
				string ext = Path.GetExtension(path).ToLowerInvariant();
				if (b.Length > 10 && b[0] == 'I' && b[1] == 'D' && b[2] == '3') Id3v2(b, s);
				else if (b.Length > 4 && b[0] == 'f' && b[1] == 'L' && b[2] == 'a' && b[3] == 'C') Flac(b, s);
				else if (b.Length > 4 && b[0] == 'O' && b[1] == 'g' && b[2] == 'g' && b[3] == 'S') Vorbis(b, s);
				if (ext == ".mp3" && s.Title == "") Id3v1(path, s);
			}
			catch { }
			if (s.Title == "")
			{
				string n = Path.GetFileNameWithoutExtension(path);
				n = Regex.Replace(n, @"^\d+[\s._-]+", "");
				int d = n.IndexOf(" - ");
				if (d > 0) { if (s.Artist == "") s.Artist = n.Substring(0, d).Trim(); s.Title = n.Substring(d + 3).Trim(); }
				else s.Title = n.Trim();
			}
		}

		static byte[] ReadHead(string path, int max)
		{
			using (var f = System.IO.File.OpenRead(path))
			{
				int n = (int)Math.Min(max, f.Length);
				byte[] b = new byte[n];
				int r = 0;
				while (r < n) { int k = f.Read(b, r, n - r); if (k <= 0) break; r += k; }
				return b;
			}
		}

		static int Syncsafe(byte[] b, int i) { return (b[i] << 21) | (b[i + 1] << 14) | (b[i + 2] << 7) | b[i + 3]; }
		static int Be32(byte[] b, int i) { return (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]; }

		static string Text(byte[] b, int i, int n)
		{
			if (n <= 1) return "";
			byte enc = b[i];
			string s;
			if (enc == 1 || enc == 2) s = (enc == 2 ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(b, i + 1, n - 1);
			else if (enc == 3) s = Encoding.UTF8.GetString(b, i + 1, n - 1);
			else s = Encoding.GetEncoding("iso-8859-1").GetString(b, i + 1, n - 1);
			return s.Replace("\uFEFF", "").Replace("\uFFFE", "").TrimEnd('\0').Trim();
		}

		static void Id3v2(byte[] b, Song s)
		{
			int ver = b[3], size = Syncsafe(b, 6) + 10, i = 10;
			if ((b[5] & 0x40) != 0) i += ver == 4 ? Syncsafe(b, 10) : Be32(b, 10) + 4;
			while (i + 10 < Math.Min(size, b.Length))
			{
				string id = Encoding.ASCII.GetString(b, i, ver == 2 ? 3 : 4);
				int len = ver == 2 ? (b[i + 3] << 16) | (b[i + 4] << 8) | b[i + 5] : ver == 4 ? Syncsafe(b, i + 4) : Be32(b, i + 4);
				int hdr = ver == 2 ? 6 : 10;
				if (len <= 0 || id[0] == '\0' || i + hdr + len > b.Length) break;
				string v = Text(b, i + hdr, len);
				if (id == "TIT2" || id == "TT2") s.Title = v;
				else if (id == "TPE1" || id == "TP1") s.Artist = v;
				else if (id == "TALB" || id == "TAL") s.Album = v;
				i += hdr + len;
			}
		}

		static void Id3v1(string path, Song s)
		{
			using (var f = System.IO.File.OpenRead(path))
			{
				if (f.Length < 128) return;
				f.Seek(-128, SeekOrigin.End);
				byte[] b = new byte[128];
				f.Read(b, 0, 128);
				if (b[0] != 'T' || b[1] != 'A' || b[2] != 'G') return;
				var e = Encoding.GetEncoding("iso-8859-1");
				Func<int, int, string> t = (o, n) => e.GetString(b, o, n).TrimEnd('\0', ' ');
				if (s.Title == "") s.Title = t(3, 30);
				if (s.Artist == "") s.Artist = t(33, 30);
				if (s.Album == "") s.Album = t(63, 30);
			}
		}

		static void Comments(byte[] b, int i, Song s)
		{
			int vlen = BitConverter.ToInt32(b, i); i += 4 + vlen;
			int n = BitConverter.ToInt32(b, i); i += 4;
			for (int k = 0; k < n && i + 4 <= b.Length; k++)
			{
				int len = BitConverter.ToInt32(b, i); i += 4;
				if (len < 0 || i + len > b.Length) break;
				string c = Encoding.UTF8.GetString(b, i, len); i += len;
				int eq = c.IndexOf('=');
				if (eq < 0) continue;
				string key = c.Substring(0, eq).ToUpperInvariant(), v = c.Substring(eq + 1).Trim();
				if (key == "TITLE") s.Title = v; else if (key == "ARTIST") s.Artist = v; else if (key == "ALBUM") s.Album = v;
			}
		}

		static void Vorbis(byte[] b, Song s)
		{
			// the comment header: 0x03 "vorbis" (Ogg Vorbis) or "OpusTags"
			for (int i = 0; i + 8 < b.Length; i++)
			{
				if (b[i] == 3 && b[i + 1] == 'v' && b[i + 2] == 'o' && b[i + 3] == 'r' && b[i + 4] == 'b' && b[i + 5] == 'i' && b[i + 6] == 's') { Comments(b, i + 7, s); return; }
				if (b[i] == 'O' && Encoding.ASCII.GetString(b, i, 8) == "OpusTags") { Comments(b, i + 8, s); return; }
			}
		}

		static void Flac(byte[] b, Song s)
		{
			int i = 4;
			while (i + 4 <= b.Length)
			{
				bool last = (b[i] & 0x80) != 0;
				int type = b[i] & 0x7F, len = (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
				if (type == 4 && i + 4 + len <= b.Length) { Comments(b, i + 4, s); return; }
				i += 4 + len;
				if (last) break;
			}
		}
	}

	// album covers (1.7): the picture in the song's own tags (ID3v2 APIC / PIC, FLAC PICTURE, Ogg / Opus
	// METADATA_BLOCK_PICTURE), else cover / folder / front / album .jpg / .png next to it -> covers\<song file>.png, at most 256 x 256
	public static class Covers
	{
		public const int SIZE = 512;      // 1.7: was 256, soft on a 4K screen

		public static string PathFor(string game, string file) { return Path.Combine(Path.Combine(Store.Dir(game), "covers"), file + ".png"); }

		// the cover's name: your songs by file, Heat 5's own by artist and title (the H5 Audio plugin builds the same name)
		public static string Safe(string s) { return Regex.Replace((s ?? "").Trim(), @"[\\/:*?""<>|\x00-\x1f]", "_"); }
		public static string NameFor(Song s)
		{
			if (s.Kind == "user") return s.File;
			if (s.Kind == "heat5") return Path.Combine("heat5", Safe(s.Artist) + " - " + Safe(s.Title));
			if (s.Kind == "ultra" && !string.IsNullOrEmpty(s.File)) return Path.Combine("ultra", Safe(s.File));
			return null;
		}

		public static bool Has(string game, string file) { return File.Exists(PathFor(game, file)); }

		// a cover for a song from its own file (or the pictures in its folder); false when there is none
		public static bool Make(string game, string file, string from)
		{
			try
			{
				byte[] pic = Embedded(from);
				if (pic != null) using (var ms = new MemoryStream(pic)) using (Image im = Image.FromStream(ms)) { Save(game, file, im); return true; }
			}
			catch { }
			string dir = Path.GetDirectoryName(Path.GetFullPath(from));
			if (dir == Path.GetFullPath(Store.Dir(game))) return false;     // the game's music folder: its pictures are not this song's
			foreach (string n in new[] { "cover", "folder", "front", "album", "albumart" })
				foreach (string ext in new[] { ".jpg", ".jpeg", ".png" })
				{
					string p = Path.Combine(dir, n + ext);
					if (!File.Exists(p)) continue;
					try { using (Image im = Image.FromFile(p)) { Save(game, file, im); return true; } } catch { }
				}
			return false;
		}

		public static void Save(string game, string file, Image im)
		{
			string dst = PathFor(game, file);
			Directory.CreateDirectory(Path.GetDirectoryName(dst));
			double k = Math.Min(1.0, Math.Min((double)SIZE / im.Width, (double)SIZE / im.Height));
			int w = Math.Max(1, (int)Math.Round(im.Width * k)), h = Math.Max(1, (int)Math.Round(im.Height * k));
			using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
			{
				using (Graphics g = Graphics.FromImage(bmp))
				{
					g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
					g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
					g.DrawImage(im, 0, 0, w, h);
				}
				string tmp = dst + ".tmp";
				bmp.Save(tmp, System.Drawing.Imaging.ImageFormat.Png);
				if (File.Exists(dst)) File.Delete(dst);
				File.Move(tmp, dst);
			}
		}

		public static void Remove(string game, string file)
		{
			try { File.Delete(PathFor(game, file)); } catch { }
		}

		static byte[] Head(string path)
		{
			using (var f = File.OpenRead(path))
			{
				int n = (int)Math.Min(32 << 20, f.Length);
				byte[] b = new byte[n];
				int r = 0;
				while (r < n) { int k = f.Read(b, r, n - r); if (k <= 0) break; r += k; }
				return b;
			}
		}

		static int Be32(byte[] b, int i) { return (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]; }
		static int Syncsafe(byte[] b, int i) { return (b[i] << 21) | (b[i + 1] << 14) | (b[i + 2] << 7) | b[i + 3]; }

		// the front cover (picture type 3) when there is one, else the first picture
		public static byte[] Embedded(string path)
		{
			byte[] b = Head(path);
			var pics = new List<KeyValuePair<int, byte[]>>();
			if (b.Length > 10 && b[0] == 'I' && b[1] == 'D' && b[2] == '3') Id3(b, pics);
			else if (b.Length > 4 && b[0] == 'f' && b[1] == 'L' && b[2] == 'a' && b[3] == 'C') Flac(b, pics);
			else if (b.Length > 4 && b[0] == 'O' && b[1] == 'g' && b[2] == 'g' && b[3] == 'S') Ogg(b, pics);
			if (pics.Count == 0) return null;
			var front = pics.FirstOrDefault(p => p.Key == 3);
			return (front.Value ?? pics[0].Value);
		}

		static void Id3(byte[] b, List<KeyValuePair<int, byte[]>> pics)
		{
			int ver = b[3], size = Syncsafe(b, 6) + 10, i = 10;
			if ((b[5] & 0x40) != 0) i += ver == 4 ? Syncsafe(b, 10) : Be32(b, 10) + 4;
			while (i + 10 < Math.Min(size, b.Length))
			{
				string id = Encoding.ASCII.GetString(b, i, ver == 2 ? 3 : 4);
				int len = ver == 2 ? (b[i + 3] << 16) | (b[i + 4] << 8) | b[i + 5] : ver == 4 ? Syncsafe(b, i + 4) : Be32(b, i + 4);
				int hdr = ver == 2 ? 6 : 10;
				if (len <= 0 || id[0] == '\0' || i + hdr + len > b.Length) break;
				int s = i + hdr, end = s + len;
				if (id == "APIC" || id == "PIC")
				{
					try
					{
						byte enc = b[s];
						int j = s + 1;
						if (id == "PIC") j += 3; else { while (j < end && b[j] != 0) j++; j++; }      // image format / mime type
						int type = b[j++];
						if (enc == 1 || enc == 2) { while (j + 1 < end && (b[j] != 0 || b[j + 1] != 0)) j += 2; j += 2; }  // description
						else { while (j < end && b[j] != 0) j++; j++; }
						if (j < end) { byte[] d = new byte[end - j]; Buffer.BlockCopy(b, j, d, 0, d.Length); pics.Add(new KeyValuePair<int, byte[]>(type, d)); }
					}
					catch { }
				}
				i = end;
			}
		}

		// a FLAC PICTURE block (also what Ogg's METADATA_BLOCK_PICTURE holds, base64)
		static void Picture(byte[] b, int i, List<KeyValuePair<int, byte[]>> pics)
		{
			int type = Be32(b, i); i += 4;
			int ml = Be32(b, i); i += 4 + ml;
			int dl = Be32(b, i); i += 4 + dl;
			i += 16;
			int n = Be32(b, i); i += 4;
			if (n > 0 && i + n <= b.Length) { byte[] d = new byte[n]; Buffer.BlockCopy(b, i, d, 0, n); pics.Add(new KeyValuePair<int, byte[]>(type, d)); }
		}

		static void Flac(byte[] b, List<KeyValuePair<int, byte[]>> pics)
		{
			int i = 4;
			while (i + 4 <= b.Length)
			{
				bool last = (b[i] & 0x80) != 0;
				int type = b[i] & 0x7F, len = (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
				if (type == 6 && i + 4 + len <= b.Length) try { Picture(b, i + 4, pics); } catch { }
				i += 4 + len;
				if (last) break;
			}
		}

		// Ogg: the comment packet can span pages - its pages' bodies joined, then METADATA_BLOCK_PICTURE=<base64>
		static void Ogg(byte[] b, List<KeyValuePair<int, byte[]>> pics)
		{
			var body = new MemoryStream();
			int i = 0, pages = 0;
			while (i + 27 <= b.Length && b[i] == 'O' && b[i + 1] == 'g' && b[i + 2] == 'g' && b[i + 3] == 'S' && pages < 2000)
			{
				int segs = b[i + 26], len = 0;
				if (i + 27 + segs > b.Length) break;
				for (int k = 0; k < segs; k++) len += b[i + 27 + k];
				int s = i + 27 + segs;
				if (s + len > b.Length) break;
				body.Write(b, s, len);
				i = s + len;
				pages++;
				if (body.Length > (32 << 20)) break;
			}
			byte[] all = body.ToArray();
			byte[] key = Encoding.ASCII.GetBytes("METADATA_BLOCK_PICTURE=");
			for (int p = 0; p + key.Length < all.Length; p++)
			{
				bool hit = true;
				for (int k = 0; k < key.Length && hit; k++) hit = char.ToUpperInvariant((char)all[p + k]) == key[k];
				if (!hit) continue;
				int len = p >= 4 ? BitConverter.ToInt32(all, p - 4) - key.Length : -1;
				int s = p + key.Length;
				if (len <= 0 || s + len > all.Length) continue;
				try { byte[] blk = Convert.FromBase64String(Encoding.ASCII.GetString(all, s, len)); Picture(blk, 0, pics); } catch { }
				p = s + len - 1;
			}
		}
	}

	// covers for Heat 5's own songs (1.7, nothing downloaded:
	// they are set up with the program): Heat 5 has no album art; the
	// covers come with this program (heat5_covers\<artist> - <title>.png next to it) and are copied into the game when it is set up.
	// Nothing is downloaded.
	public static class Heat5Covers
	{
		public static string Bundled { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "heat5_covers"); } }

		static string Src(Song s) { return Path.Combine(Bundled, Covers.Safe(s.Artist) + " - " + Covers.Safe(s.Title) + ".png"); }

		// copies the covers that come with this program for Heat 5's songs that have none yet; returns how many
		public static int Install(string game, IEnumerable<Song> heat5)
		{
			int n = 0;
			foreach (Song s in heat5)
			{
				try
				{
					string name = Covers.NameFor(s), src = Src(s);
					if (name == null || Covers.Has(game, name) || !File.Exists(src)) continue;
					string dst = Covers.PathFor(game, name);
					Directory.CreateDirectory(Path.GetDirectoryName(dst));
					File.Copy(src, dst, false);
					n++;
				}
				catch { }
			}
			return n;
		}
	}

	// album names found online (1.7): H5TrackLoader\music\covers\albums.txt, one
	// "<cover name>|<album>" a line; Heat 5's 11 songs come with the program (heat5_covers\albums.txt), so they need nothing online.
	// Only fills songs whose own album is empty; the game does not show albums, this is for the list.
	public static class Albums
	{
		static string FileFor(string game) { return Path.Combine(Path.GetDirectoryName(Covers.PathFor(game, "x.png")), "albums.txt"); }
		static string Bundled { get { return Path.Combine(Heat5Covers.Bundled, "albums.txt"); } }
		static string K(string k) { return k == null ? null : k.Replace('\\', '/').Trim(); }      // same file on Windows and Linux

		static Dictionary<string, string> Read(string file, Dictionary<string, string> into, bool strict = false)
		{
			try
			{
				if (File.Exists(file))
					foreach (string l in File.ReadAllLines(file, Encoding.UTF8))
					{
						int i = l.IndexOf('|');      // keys never hold "|" (cover names are made safe)
						if (l.StartsWith("#") || i <= 0) continue;
						string k = K(l.Substring(0, i)), v = l.Substring(i + 1).Trim();
						if (k != "" && v != "") into[k] = v;
					}
			}
			catch { if (strict) throw; }      // Add must not rewrite the file from a half-read list
			return into;
		}

		public static void Fill(string game, IEnumerable<Song> songs)
		{
			var map = Read(FileFor(game), Read(Bundled, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));
			foreach (Song s in songs)
			{
				string k = K(Covers.NameFor(s)), a;
				if (s.Album.Trim() == "" && k != null && map.TryGetValue(k, out a)) s.Album = a;
			}
		}

		public static void Add(string game, Dictionary<string, string> found)
		{
			if (found.Count == 0) return;
			string f = FileFor(game);
			var map = Read(f, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), true);
			foreach (var kv in found)
			{
				string v = kv.Value.Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Trim();
				if (kv.Key != null && v != "") map[K(kv.Key)] = v;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(f));
			var lines = new List<string> { "# Heat 5 Music Manager - album names found online: <cover name>|<album>" };
			lines.AddRange(map.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => x.Key + "|" + x.Value));
			File.WriteAllLines(f + ".tmp", lines.ToArray(), new UTF8Encoding(false));      // whole file or nothing
			if (File.Exists(f)) File.Delete(f);
			File.Move(f + ".tmp", f);
		}
	}

	// "Check for updates" (1.8): only when that button
	// is pressed, one request to GitHub's API for the newest release of the public repository; nothing about the user is sent
	// (a generic User-Agent, as GitHub requires one). A newer release only opens its page in the browser: nothing is downloaded or run.
	public static class Updates
	{
		public const string REPO = "GrackleCrow/H5MusicManager";
		public static Version Current { get { return typeof(Updates).Assembly.GetName().Version; } }

		// the newest release: its version (from the tag, "v1.9" -> 1.9), name and page; throws on a network or format error
		public static Version Latest(out string name, out string page)
		{
			try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }     // TLS 1.2 on .NET Framework 4.5
			var rq = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + REPO + "/releases/latest");
			rq.UserAgent = "Heat5MusicManager";
			rq.Accept = "application/vnd.github+json";
			rq.Timeout = 15000;
			rq.ReadWriteTimeout = 15000;
			string json;
			HttpWebResponse rs;
			try { rs = (HttpWebResponse)rq.GetResponse(); }
			catch (WebException we)
			{
				var er = we.Response as HttpWebResponse;
				bool none = er != null && er.StatusCode == HttpStatusCode.NotFound;
				if (we.Response != null) we.Response.Close();
				if (none) throw new IOException("no release found on GitHub yet");
				throw;
			}
			using (rs)
			using (var rd = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
			{
				char[] buf = new char[1 << 20];
				int n = rd.ReadBlock(buf, 0, buf.Length);      // a release's JSON is a few KB; more than 1 MB is not read
				json = new string(buf, 0, n);
			}
			var d = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
			if (d == null) throw new IOException("no release information");
			object o;
			string tag = d.TryGetValue("tag_name", out o) && o != null ? o.ToString() : "";
			name = d.TryGetValue("name", out o) && o != null ? o.ToString() : tag;
			page = d.TryGetValue("html_url", out o) && o != null ? o.ToString() : "";
			// only this repository's own pages are opened
			if (!page.StartsWith("https://github.com/" + REPO + "/", StringComparison.OrdinalIgnoreCase)) page = "https://github.com/" + REPO + "/releases/latest";
			var m = System.Text.RegularExpressions.Regex.Match(tag, @"(\d+)(\.\d+){0,3}");
			if (!m.Success) throw new IOException("unexpected release tag '" + tag + "'");
			string v = m.Value; if (v.IndexOf('.') < 0) v += ".0";
			return new Version(v);
		}

		// 1.8 and 1.8.0.0 are the same version
		public static bool Newer(Version a, Version b)
		{
			Func<Version, Version> n = x => new Version(x.Major, x.Minor, Math.Max(0, x.Build), Math.Max(0, x.Revision));
			return n(a) > n(b);
		}

		public static string Short(Version v)
		{
			return v.Build > 0 ? v.ToString(3) : v.ToString(2);
		}
	}

	// "Find missing covers" (1.7): the only part of the
	// program that goes online, and only when that button is pressed (after asking). Apple's iTunes Search API first, then MusicBrainz /
	// Cover Art Archive; only each song's artist and title are sent.
	public static class OnlineCovers
	{
		const string UA = "Heat5MusicManager/1.9 ( https://github.com/" + Updates.REPO + " )";   // MusicBrainz asks for a contact URL
		const int MAX = 8 << 20;
		static DateTime s_lastMb = DateTime.MinValue, s_lastIt = DateTime.MinValue;

		static OnlineCovers()
		{
			try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }     // TLS 1.2 on .NET Framework 4.5
		}

		// the body (at most 8 MB) and its content type; a failed request's response is closed (it would hold one of the 2 connections per host)
		static string Get(string url, out byte[] bytes)
		{
			var rq = (HttpWebRequest)WebRequest.Create(url);
			rq.UserAgent = UA;
			rq.Timeout = 20000;
			rq.ReadWriteTimeout = 20000;
			rq.AllowAutoRedirect = true;
			try
			{
				using (var rs = (HttpWebResponse)rq.GetResponse())
				using (var st = rs.GetResponseStream())
				using (var ms = new MemoryStream())
				{
					byte[] buf = new byte[65536];
					int n;
					while ((n = st.Read(buf, 0, buf.Length)) > 0)
					{
						ms.Write(buf, 0, n);
						if (ms.Length > MAX) throw new IOException("too big");
					}
					bytes = ms.ToArray();
					return rs.ContentType ?? "";
				}
			}
			catch (WebException e)
			{
				if (e.Response != null) e.Response.Close();
				throw;
			}
		}

		static int Status(WebException e) { var hr = e.Response as HttpWebResponse; return hr == null ? 0 : (int)hr.StatusCode; }

		static object Json(string url, bool mb)
		{
			byte[] b = null;
			for (int k = 0; ; k++)      // MusicBrainz says 503 when it is busy: wait and ask again (twice)
			{
				// MusicBrainz: at most one request a second; iTunes: about 20 a minute
				double wait = (mb ? 1100 : 2500) - (DateTime.UtcNow - (mb ? s_lastMb : s_lastIt)).TotalMilliseconds;
				if (wait > 0) System.Threading.Thread.Sleep((int)Math.Min(wait, 3000));
				try { Get(url, out b); break; }
				catch (WebException e)
				{
					int st = Status(e);      // 503 busy / 429 too many requests: wait and ask again
					if (k >= 2 || (st != 503 && st != 429)) throw;
					System.Threading.Thread.Sleep((st == 429 ? 10000 : 2000) * (k + 1));
				}
				finally { if (mb) s_lastMb = DateTime.UtcNow; else s_lastIt = DateTime.UtcNow; }
			}
			return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 1 << 24 }.DeserializeObject(Encoding.UTF8.GetString(b));
		}

		static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
		static IEnumerable<object> A(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v is object[] ? (object[])v : new object[0]; }

		// "Keep the Car Running" = "Keep The Car Running"; "(Remastered)" etc. left out
		static string Norm(string s)
		{
			s = Regex.Replace((s ?? "").ToLowerInvariant(), @"\(.*?\)|\[.*?\]", " ");
			s = s.Replace("&", " and ");
			return Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
		}

		// a karaoke / tribute / live / instrumental copy is not the song
		static bool OtherVersion(string found, string wanted)
		{
			string f = (found ?? "").ToLowerInvariant(), w = (wanted ?? "").ToLowerInvariant();
			foreach (string x in new[] { "karaoke", "tribute", "instrumental", "live", "remix", "acoustic" })
				if (Regex.IsMatch(f, @"\b" + x + @"\b") && !Regex.IsMatch(w, @"\b" + x + @"\b")) return true;
			return false;
		}

		static string LastWord(string a) { string[] w = Norm(a).Split(' '); return w[w.Length - 1]; }

		// the same artist: one name holds the other ("Andrew Leahey" / "Andrew Leahey & The Homestead"), or the same last name of 4+ letters
		// ("Matthew Szlachetka" / "Szlachetka")
		static bool SameArtist(string a, string b)
		{
			string x = Norm(a), y = Norm(b);
			if (x == "" || y == "") return false;
			if ((" " + x + " ").Contains(" " + y + " ") || (" " + y + " ").Contains(" " + x + " ")) return true;
			string last = LastWord(a);
			return last.Length >= 4 && y.Split(' ').Contains(last);
		}

		// iTunes names singles "Song - Single" / "Song - EP"
		static string AlbumName(string a) { return Regex.Replace(a ?? "", @"\s+-\s+(Single|EP)\s*$", "", RegexOptions.IgnoreCase).Trim(); }

		static byte[] Itunes(string artist, string title, bool wantCover, out string album)
		{
			album = "";
			var terms = new List<string> { artist + " " + title };
			if (LastWord(artist).Length >= 4 && LastWord(artist) != Norm(artist)) terms.Add(LastWord(artist) + " " + title);
			foreach (string term in terms)
			{
				object r = Json("https://itunes.apple.com/search?entity=song&limit=25&term=" + Uri.EscapeDataString(term), false);
				foreach (object x in A(r, "results"))
				{
					string tn = S(x, "trackName"), art = S(x, "artworkUrl100");
					if (Norm(tn) == Norm(title) && !OtherVersion(tn + " " + S(x, "collectionName"), title) && SameArtist(artist, S(x, "artistName")))
					{
						string ca = S(x, "collectionArtistName");
						if (album == "" && (ca == "" || SameArtist(artist, ca))) album = AlbumName(S(x, "collectionName"));      // not a "Various Artists" compilation
						if (!wantCover) { if (album != "") return null; continue; }
						if (art == "") continue;
						byte[] b;
						string ct = Get(Regex.Replace(art, @"/\d+x\d+(bb)?\.(jpg|png)$", "/600x600bb.jpg"), out b);
						if (ct.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && b.Length > 0) return b;
					}
				}
			}
			return null;
		}

		static string Lucene(string s) { return Regex.Replace(s ?? "", @"[\\""]", " ").Trim(); }

		static byte[] MusicBrainz(string artist, string title, bool wantCover, out string album)
		{
			album = "";
			string q = "recording:\"" + Lucene(title) + "\" AND artist:\"" + Lucene(artist) + "\"";
			object r = Json("https://musicbrainz.org/ws/2/recording?fmt=json&limit=10&query=" + Uri.EscapeDataString(q), true);
			var seen = new HashSet<string>();
			foreach (object rec in A(r, "recordings"))
			{
				if (Norm(S(rec, "title")) != Norm(title) || OtherVersion(S(rec, "title") + " " + S(rec, "disambiguation"), title)) continue;
				if (!A(rec, "artist-credit").Any(c => SameArtist(artist, S(c, "name")))) continue;
				foreach (object rel in A(rec, "releases"))
				{
					string id = S(rel, "id");
					if (id == "" || OtherVersion(S(rel, "title"), title) || !seen.Add(id)) continue;
					if (seen.Count > 3) return null;      // a few releases only
					if (album == "") album = S(rel, "title").Trim();
					if (!wantCover) { if (album != "") return null; continue; }
					try
					{
						byte[] b;
						string ct = Get("https://coverartarchive.org/release/" + id + "/front-500", out b);
						if (ct.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && b.Length > 0) return b;
					}
					catch (WebException e) { if (Status(e) != 404) throw; }      // 404 = that release has no cover
				}
			}
			return null;
		}

		// one song: its picture (when wantCover) and album name. true = a picture was saved; album = "" when none was found.
		// Throws when neither place could be reached.
		public static bool Find(string game, Song s, bool wantCover, out string album)
		{
			album = "";
			bool wantAlbum = s.Album.Trim() == "";
			if (Norm(s.Title) == "" || Norm(s.Artist) == "" || (!wantCover && !wantAlbum)) return false;
			byte[] img = null;
			Exception err = null;
			string a1 = "", a2 = "";
			try { img = Itunes(s.Artist, s.Title, wantCover, out a1); } catch (Exception e) { err = e; }
			if ((wantCover && img == null) || (wantAlbum && a1 == ""))
			{
				try { byte[] m = MusicBrainz(s.Artist, s.Title, wantCover && img == null, out a2); if (img == null) img = m; }
				catch (Exception e) { err = err ?? e; }
			}
			album = a1 != "" ? a1 : a2;
			// something wanted is still missing and a source could not be reached: counted as "could not be looked up"
			if (err != null && ((wantCover && img == null) || (wantAlbum && album == ""))) { if (img != null) Save(game, s, img); throw err; }
			if (img == null) return false;
			Save(game, s, img);
			return true;
		}

		static void Save(string game, Song s, byte[] img)
		{
			using (var ms = new MemoryStream(img)) using (Image im = Image.FromStream(ms)) Covers.Save(game, Covers.NameFor(s), im);
		}

	}

	public static class Store
	{
		public static string Dir(string game) { return Game.MusicDir(game); }

		static IEnumerable<string[]> Lines(string file)
		{
			if (!File.Exists(file)) yield break;
			foreach (string l in File.ReadAllLines(file))
			{
				if (l.Trim().Length == 0 || l.Trim().StartsWith("#")) continue;
				yield return l.Split('|');
			}
		}

		static string F(string[] f, int i) { return i < f.Length ? f[i].Trim() : ""; }

		// Heat 5's own songs: the loader's list (written at game start), else the FMOD bank's event properties
		static List<Song> Heat5(string game)
		{
			var list = new List<Song>();
			foreach (string[] f in Lines(Path.Combine(Dir(game), "heat5_songs.txt")))
				if (f.Length >= 2) list.Add(new Song { Kind = "heat5", File = "", Artist = F(f, 0), Title = F(f, 1) });
			if (list.Count > 0) return list;
			string bank = Path.Combine(game, Path.Combine("NASCARHeat5_Data", Path.Combine("StreamingAssets", Path.Combine("PC", Path.Combine("FMOD", "Music Bank.bank")))));
			if (!File.Exists(bank)) return list;
			byte[] b = File.ReadAllBytes(bank);
			var strs = new List<string>();
			foreach (Match m in Regex.Matches(Encoding.GetEncoding("iso-8859-1").GetString(b), @"[\x20-\x7e]{2,}")) strs.Add(m.Value);
			string artist = "", album = "";
			for (int i = 0; i + 1 < strs.Count; i++)
			{
				if (strs[i] == "Artist") artist = strs[i + 1];
				else if (strs[i] == "AlbumTitle") album = strs[i + 1];
				else if (strs[i] == "SongTitle")
				{
					string t = strs[i + 1].Trim();
					if (t != "RightThereAllAlong" && !t.Contains("Right There All Along"))
						list.Add(new Song { Kind = "heat5", File = "", Artist = artist.Trim(), Title = t, Album = album == "SongTitle" ? "" : album });
					artist = album = "";
				}
			}
			return list;
		}

		public static List<Song> Load(string game)
		{
			var all = new List<Song>();
			var off = new HashSet<string>(Lines(Path.Combine(Dir(game), "off.txt")).Select(f => string.Join("|", f).Trim()), StringComparer.OrdinalIgnoreCase);
			all.AddRange(Heat5(game));
			string ultra = Path.Combine(Path.Combine(Path.Combine(game, "H5TrackLoader"), "ultra"), "music");
			foreach (string[] f in Lines(Path.Combine(ultra, "music.txt")))
				if (f.Length >= 3) all.Add(new Song { Kind = "ultra", File = F(f, 0), Artist = F(f, 1), Title = F(f, 2), Album = F(f, 3) });
			foreach (Song s in all) s.On = !off.Contains(s.Key);
			foreach (string[] f in Lines(Path.Combine(Dir(game), "music.txt")))
			{
				if (f.Length < 4) continue;
				string mode = F(f, 5);
				all.Add(new Song { Kind = "user", On = F(f, 0) == "1", File = F(f, 1), Artist = F(f, 2), Title = F(f, 3), Album = F(f, 4),
					Replaces = mode.StartsWith("replace:", StringComparison.OrdinalIgnoreCase) ? mode.Substring(8).Trim() : null });
			}
			Albums.Fill(game, all);      // only songs with no album of their own; yours get it into music.txt on Save
			return all;
		}

		static string Clean(string s) { return (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Trim(); }

		public static void Save(string game, List<Song> all)
		{
			string d = Dir(game);
			Directory.CreateDirectory(d);
			var mus = new List<string> {
				"# Heat 5 Music Manager - your songs, read by the H5 Track Loader at game start.",
				"# on|file|artist|title|album|add  or  on|file|artist|title|album|replace:<Heat 5 song title>" };
			foreach (Song s in all.Where(x => x.Kind == "user"))
				mus.Add(string.Join("|", new[] { s.On ? "1" : "0", Clean(s.File), Clean(s.Artist), Clean(s.Title), Clean(s.Album),
					s.Replaces == null ? "add" : "replace:" + Clean(s.Replaces) }));
			File.WriteAllLines(Path.Combine(d, "music.txt"), mus.ToArray(), new UTF8Encoding(false));
			var off = new List<string> { "# Heat 5 Music Manager - songs switched off (heat5:<title> / ultra:<file>)" };
			foreach (Song s in all.Where(x => x.Kind != "user" && !x.On)) off.Add(s.Key);
			File.WriteAllLines(Path.Combine(d, "off.txt"), off.ToArray(), new UTF8Encoding(false));
		}

		public static string Import(string game, string src)
		{
			string d = Dir(game);
			Directory.CreateDirectory(d);
			string name = Regex.Replace(Path.GetFileName(src), @"[|\\/:*?""<>]", "_");
			string dst = Path.Combine(d, name);
			int n = 2;
			while (File.Exists(dst))
				dst = Path.Combine(d, Path.GetFileNameWithoutExtension(name) + " (" + n++ + ")" + Path.GetExtension(name));
			File.Copy(src, dst);
			return Path.GetFileName(dst);
		}
	}

	public class MainForm : Form
	{
		const string ADD = "Add to the rotation";
		string game;
		List<Song> songs = new List<Song>();
		bool dirty, filling;
		readonly Label lblTitle = new Label(), lblGame = new Label(), lblStatus = new Label();
		readonly DataGridView grid = new DataGridView();
		readonly List<Image> thumbs = new List<Image>();
		// the screen's scale (1.75 at 168 dpi): the layout is drawn at that size, so it is sharp and nothing is squeezed
		float K = 1f;
		int P(float v) { return (int)Math.Round(v * K); }
		readonly PictureBox picCover = new PictureBox();
		readonly TextBox txtArtist = new TextBox(), txtTitle = new TextBox(), txtAlbum = new TextBox();
		readonly ComboBox cmbUse = new ComboBox();
		readonly Button btnCover = new Button(), btnFind = new Button(), btnAdd = new Button(), btnRemove = new Button(), btnSave = new Button(), btnGame = new Button(), btnFolder = new Button(), btnAddon = new Button(), btnUpdate = new Button();
		readonly CheckBox chkAll = new CheckBox();

		// 1.7 : a dark theme, flat buttons, covers in the list
		static readonly Color BG = Color.FromArgb(24, 25, 30), PANEL = Color.FromArgb(32, 34, 41), FIELD = Color.FromArgb(44, 47, 56),
			LINE = Color.FromArgb(58, 61, 72), TEXT = Color.FromArgb(232, 234, 240), DIM = Color.FromArgb(150, 155, 168),
			ACCENT = Color.FromArgb(232, 76, 61), WARN = Color.FromArgb(255, 150, 130), GOOD = Color.FromArgb(120, 200, 140);
		const int THUMB = 40, ROW = 50;

		// Mono on Linux draws fonts at 96 dpi whatever the screen's scale; Windows (DPI aware) grows points by itself
		static float s_fontK = -1f;
		static float FontK
		{
			get
			{
				if (s_fontK < 0f)
				{
					s_fontK = 1f;
					if (!Game.IsWindows) try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s_fontK = Math.Max(1f, g.DpiX / 96f); } catch { }
				}
				return s_fontK;
			}
		}

		static Font UiFont(float size, FontStyle st = FontStyle.Regular)
		{
			size *= FontK;
			foreach (string f in new[] { "Segoe UI", "Noto Sans", "DejaVu Sans" })
			{
				try { var font = new Font(f, size, st); if (font.Name == f) return font; font.Dispose(); } catch { }
			}
			return new Font(FontFamily.GenericSansSerif, size, st);
		}

		static void Flat(Button b, bool primary)
		{
			b.FlatStyle = FlatStyle.Flat;
			b.FlatAppearance.BorderSize = primary ? 0 : 1;
			b.FlatAppearance.BorderColor = LINE;
			b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(245, 100, 85) : Color.FromArgb(56, 60, 70);
			b.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(200, 60, 48) : Color.FromArgb(66, 70, 82);
			b.BackColor = primary ? ACCENT : FIELD;
			b.ForeColor = Color.White;
			b.Cursor = Cursors.Hand;
			b.UseVisualStyleBackColor = false;
		}

		static void Field(Control c)
		{
			c.BackColor = FIELD;
			c.ForeColor = TEXT;
			var tb = c as TextBox;
			if (tb != null) tb.BorderStyle = BorderStyle.FixedSingle;
			var cb = c as ComboBox;
			if (cb != null) cb.FlatStyle = FlatStyle.Flat;
		}

		public MainForm()
		{
			Text = "Heat 5 Music Manager";
			Size = new Size(1100, 720);
			MinimumSize = new Size(900, 560);
			StartPosition = FormStartPosition.CenterScreen;
			BackColor = BG;
			ForeColor = TEXT;
			Font = UiFont(9.75f);
			try { using (Graphics g = CreateGraphics()) K = Math.Max(1f, g.DpiX / 96f); } catch { }

			// header: title, game, status; game folder / H5 Audio on the right
			var top = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = PANEL };
			top.Paint += (s, e) => { using (var p = new Pen(ACCENT, 3)) e.Graphics.DrawLine(p, 0, top.Height - 2, top.Width, top.Height - 2); };
			lblTitle.Text = "Heat 5 Music Manager";
			lblTitle.Font = UiFont(17f, FontStyle.Bold);
			lblTitle.ForeColor = TEXT;
			lblTitle.AutoSize = true;
			lblTitle.Location = new Point(18, 10);
			lblGame.ForeColor = DIM;
			lblGame.SetBounds(20, 46, 700, 18);
			lblStatus.SetBounds(20, 66, 700, 18);
			btnGame.Text = "Game folder...";
			btnGame.SetBounds(940, 14, 140, 30);
			Flat(btnGame, false);
			btnGame.Click += (s, e) => PickGame();
			btnAddon.SetBounds(920, 50, 160, 30);
			Flat(btnAddon, false);
			btnAddon.Visible = false;
			btnAddon.Click += (s, e) => ToggleAddon();
			btnUpdate.Text = "Check for updates";
			btnUpdate.SetBounds(780, 14, 150, 30);
			Flat(btnUpdate, false);
			btnUpdate.Click += (s, e) => CheckUpdates();
			top.Controls.AddRange(new Control[] { lblTitle, lblGame, lblStatus, btnGame, btnAddon, btnUpdate });

			// the songs, each with its cover (or a music note)
			grid.Dock = DockStyle.Fill;
			grid.BackgroundColor = BG;
			grid.BorderStyle = BorderStyle.None;
			grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
			grid.GridColor = Color.FromArgb(38, 40, 48);
			grid.RowHeadersVisible = false;
			grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
			grid.AllowUserToResizeColumns = true;
			grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
			grid.MultiSelect = false;
			grid.AutoGenerateColumns = false;
			grid.EnableHeadersVisualStyles = false;
			grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
			grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
			grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = PANEL, ForeColor = DIM, SelectionBackColor = PANEL, SelectionForeColor = DIM,
				Font = UiFont(9f, FontStyle.Bold), Padding = new Padding(6, 0, 0, 0), Alignment = DataGridViewContentAlignment.MiddleLeft };
			grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = BG, ForeColor = TEXT, SelectionBackColor = Color.FromArgb(74, 38, 40), SelectionForeColor = Color.White,
				Font = Font, Padding = new Padding(6, 0, 6, 0), Alignment = DataGridViewContentAlignment.MiddleLeft, WrapMode = DataGridViewTriState.False };
			grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(28, 29, 35) };
			var colOn = new DataGridViewCheckBoxColumn { Name = "on", HeaderText = "On", FlatStyle = FlatStyle.Flat, SortMode = DataGridViewColumnSortMode.NotSortable };
			colOn.DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = new Padding(0) };
			var colCover = new DataGridViewImageColumn { Name = "cover", HeaderText = "", ImageLayout = DataGridViewImageCellLayout.Normal, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable };
			colCover.DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = new Padding(0), NullValue = null };
			grid.Columns.Add(colOn);
			grid.Columns.Add(colCover);
			foreach (string[] c in new[] { new[] { "title", "Song" }, new[] { "artist", "Artist" }, new[] { "album", "Album" }, new[] { "from", "From" }, new[] { "use", "Use" } })
				grid.Columns.Add(new DataGridViewTextBoxColumn { Name = c[0], HeaderText = c[1], ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
			grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty && grid.CurrentCell != null && grid.CurrentCell.ColumnIndex == 0) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
			grid.CellValueChanged += (s, e) =>
			{
				if (filling || e.RowIndex < 0 || e.ColumnIndex != 0) return;
				DataGridViewRow r = grid.Rows[e.RowIndex];
				bool on = r.Cells[0].Value is bool && (bool)r.Cells[0].Value;
				((Song)r.Tag).On = on;
				r.DefaultCellStyle.ForeColor = on ? TEXT : DIM;
				SyncAll();
				Dirty();
			};
			grid.SelectionChanged += (s, e) => { if (!filling) ShowSelected(); };
			grid.DataError += (s, e) => { e.ThrowException = false; };
			// Mono draws grid text with "&" as a shortcut mark ("Again & Again" -> "Again _Again"): doubled there; Windows shows it as it is
			if (!Game.IsWindows)
				grid.CellFormatting += (s, e) => { var v = e.Value as string; if (e.ColumnIndex >= 2 && v != null && v.Contains("&")) { e.Value = v.Replace("&", "&&"); e.FormattingApplied = true; } };

			// the selected song: its cover and details, then the buttons
			var edit = new Panel { Dock = DockStyle.Bottom, Height = 170, BackColor = PANEL };
			edit.Paint += (s, e) => { using (var p = new Pen(LINE)) e.Graphics.DrawLine(p, 0, 0, edit.Width, 0); };
			picCover.SetBounds(18, 16, 136, 136);
			picCover.SizeMode = PictureBoxSizeMode.Zoom;
			picCover.BackColor = FIELD;
			picCover.Cursor = Cursors.Hand;
			picCover.Click += (s, e) => { if (btnCover.Enabled) PickCover(); };
			Func<string, int, int, Label> lab = (t, x, y) => { var l = new Label { Text = t, AutoSize = true, ForeColor = DIM }; l.Location = new Point(x, y); return l; };
			const int X = 172;
			edit.Controls.Add(lab("ARTIST", X, 10)); txtArtist.SetBounds(X, 34, 250, 26);
			edit.Controls.Add(lab("TITLE", X + 262, 10)); txtTitle.SetBounds(X + 262, 34, 280, 26);
			edit.Controls.Add(lab("ALBUM", X + 554, 10)); txtAlbum.SetBounds(X + 554, 34, 240, 26);
			edit.Controls.Add(lab("USE", X, 66)); cmbUse.SetBounds(X, 88, 350, 26);
			cmbUse.DropDownStyle = ComboBoxStyle.DropDownList;
			foreach (Control c in new Control[] { txtArtist, txtTitle, txtAlbum, cmbUse }) Field(c);
			txtArtist.TextChanged += (s, e) => EditSelected();
			txtTitle.TextChanged += (s, e) => EditSelected();
			txtAlbum.TextChanged += (s, e) => EditSelected();
			cmbUse.SelectedIndexChanged += (s, e) => EditSelected();
			btnCover.Text = "Cover..."; btnCover.SetBounds(X + 362, 82, 110, 30); btnCover.Click += (s, e) => PickCover();
			btnFind.Text = "Find covers + albums"; btnFind.SetBounds(X + 482, 82, 170, 30); btnFind.Click += (s, e) => FindMissingCovers();

			btnAdd.Text = "+  Add songs..."; btnAdd.SetBounds(X, 124, 140, 32); btnAdd.Click += (s, e) => AddSongs();
			btnRemove.Text = "Remove"; btnRemove.SetBounds(X + 150, 124, 100, 32); btnRemove.Click += (s, e) => RemoveSelected();
			btnFolder.Text = "Open music folder"; btnFolder.SetBounds(X + 260, 124, 160, 32); btnFolder.Click += (s, e) => OpenFolder();
			chkAll.Text = "Heat 5 / mod songs on"; chkAll.AutoSize = true; chkAll.Location = new Point(X + 436, 130); chkAll.Checked = true; chkAll.ForeColor = TEXT;
			chkAll.CheckedChanged += (s, e) => { if (filling) return; foreach (Song x in songs.Where(x => x.Kind != "user")) x.On = chkAll.Checked; Fill(); Dirty(); };
			btnSave.Text = "Save"; btnSave.SetBounds(960, 124, 120, 32); btnSave.Click += (s, e) => Save();
			btnSave.Font = UiFont(9.75f, FontStyle.Bold);
			foreach (Button b in new[] { btnCover, btnFind, btnAdd, btnRemove, btnFolder }) Flat(b, false);
			Flat(btnSave, true);
			edit.Controls.AddRange(new Control[] { picCover, txtArtist, txtTitle, txtAlbum, cmbUse, btnCover, btnFind, btnAdd, btnRemove, btnFolder, chkAll, btnSave });

			Controls.Add(grid);
			Controls.Add(edit);
			Controls.Add(top);
			// right-hand buttons placed from the panels' real width (anchors set before docking pushed them off-screen under Mono)
			EventHandler place = (s, e) =>
			{
				btnGame.Left = Math.Max(P(500), top.ClientSize.Width - btnGame.Width - P(18));
				btnAddon.Left = top.ClientSize.Width - btnAddon.Width - P(18);
				btnUpdate.Left = btnGame.Left - btnUpdate.Width - P(10);
				lblGame.Width = lblStatus.Width = Math.Max(P(200), Math.Min(btnUpdate.Left, btnAddon.Left) - P(32));
				btnSave.Left = Math.Max(chkAll.Right + P(16), edit.ClientSize.Width - btnSave.Width - P(18));
				int fixedW = P(44) + P(ROW + 8) + P(110) + P(190);
				int w = grid.ClientSize.Width - fixedW - SystemInformation.VerticalScrollBarWidth - 2;
				grid.Columns[0].Width = P(44); grid.Columns[1].Width = P(ROW + 8); grid.Columns[5].Width = P(110); grid.Columns[6].Width = P(190);
				if (w > P(300)) { grid.Columns[2].Width = w * 40 / 100; grid.Columns[3].Width = w * 32 / 100; grid.Columns[4].Width = w - w * 40 / 100 - w * 32 / 100; }
			};
			top.Resize += place;
			edit.Resize += place;
			grid.Resize += place;
			Load += place;
			FormClosing += (s, e) =>
			{
				if (!dirty) return;
				var r = MessageBox.Show(this, "Save your changes?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
				if (r == DialogResult.Cancel) e.Cancel = true;
				else if (r == DialogResult.Yes && !Save()) e.Cancel = true;
			};
			Shown += (s, e) => Start();
			// everything above is in 96-dpi pixels: grown to the screen's scale (fonts are in points and grow by themselves)
			if (K > 1.01f)
			{
				foreach (Control c in new Control[] { top, edit })
				{
					c.Height = P(c.Height);
					foreach (Control x in c.Controls) if (!(x is Label && ((Label)x).AutoSize) && !(x is CheckBox)) x.SetBounds(P(x.Left), P(x.Top), P(x.Width), P(x.Height));
					else x.Location = new Point(P(x.Left), P(x.Top));
				}
				Rectangle wa = Screen.PrimaryScreen.WorkingArea;
				Size = new Size(Math.Min(P(Width), wa.Width), Math.Min(P(Height), wa.Height));
				MinimumSize = new Size(Math.Min(P(900), wa.Width), Math.Min(P(560), wa.Height));
			}
			grid.RowTemplate.Height = P(ROW);
			grid.ColumnHeadersHeight = P(34);
		}

		// a song's picture for the list / the preview: its cover, else a music note
		readonly Dictionary<string, Image> coverCache = new Dictionary<string, Image>();
		Image Note(int size)
		{
			var bmp = new Bitmap(size, size);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
				g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
				using (var b = new SolidBrush(FIELD)) g.FillRectangle(b, 0, 0, size, size);
				using (var f = new Font(UiFont(9f).FontFamily, size * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel))
					TextRenderer.DrawText(g, "♪", f, new Rectangle(0, 0, size, size), DIM, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			}
			return bmp;
		}

		Image CoverImage(Song s)
		{
			string name = game == null ? null : Covers.NameFor(s);
			string p = name == null ? null : Covers.PathFor(game, name);
			if (p == null || !File.Exists(p)) return null;
			var fi = new FileInfo(p);
			string key = p + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
			Image im;
			if (coverCache.TryGetValue(key, out im)) return im;
			foreach (string k in coverCache.Keys.Where(k => k.StartsWith(p + "|")).ToList()) { if (coverCache[k] != null) coverCache[k].Dispose(); coverCache.Remove(k); }
			try { using (var fs = File.OpenRead(p)) using (var src = Image.FromStream(fs)) im = new Bitmap(src); } catch { im = null; }
			coverCache[key] = im;
			return im;
		}

		static Image Thumb(Image src, int size)
		{
			var bmp = new Bitmap(size, size);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
				g.Clear(FIELD);
				double k = Math.Min((double)size / src.Width, (double)size / src.Height);
				int w = (int)(src.Width * k), h = (int)(src.Height * k);
				g.DrawImage(src, (size - w) / 2, (size - h) / 2, w, h);
			}
			return bmp;
		}

		void Start()
		{
			game = Game.Remembered() ?? Game.Find();
			if (game == null) PickGame(); else LoadGame(game);
		}

		void PickGame()
		{
			using (var d = new FolderBrowserDialog { Description = "Pick the NASCAR Heat 5 folder (the one with NASCARHeat5.exe)" })
			{
				if (game != null) d.SelectedPath = game;
				if (d.ShowDialog(this) != DialogResult.OK) { if (game == null) Status("No game folder - pick the NASCAR Heat 5 folder.", true); return; }
				if (!Game.IsGame(d.SelectedPath)) { MessageBox.Show(this, "NASCARHeat5.exe is not in that folder.", Text); return; }
				game = d.SelectedPath;
				Game.Remember(game);
				LoadGame(game);
			}
		}

		void LoadGame(string g)
		{
			lblGame.Text = "Game: " + g;
			try
			{
				if (Game.UpdatePlugin(g))
					MessageBox.Show(this, "The H5 Audio plugin in " + Path.Combine("Mods", Game.PLUGIN_MOD) + " was updated. H5 Core puts it in place the next time NASCAR Heat 5 starts.", Text);
			}
			catch (Exception ex) { MessageBox.Show(this, "The H5 Audio plugin could not be updated: " + ex.Message, Text); }
			if (Game.Detect(g) == Game.Mode.NeedsPlugin && Game.PluginAvailable && !pluginAsked.Contains(g))
			{
				// H5 Core and a track loader without music: the H5 Audio plugin goes into Mods by itself, then this says what was done
				pluginAsked.Add(g);
				try
				{
					Game.InstallPlugin(g);
					MessageBox.Show(this, "The H5 Audio plugin (music and spotters) is now in " + Path.Combine("Mods", Game.PLUGIN_MOD) + ". H5 Core puts it in place the next time NASCAR Heat 5 starts.\n\n\"Switch off H5 Audio\" takes it out again.", Text);
				}
				catch (Exception ex) { MessageBox.Show(this, "The H5 Audio plugin could not be installed: " + ex.Message, Text); }
			}
			Game.Mode m = Game.Detect(g);
			MaybeMoveAddonSongs(g, m);
			btnAddon.Visible = m == Game.Mode.Addon || m == Game.Mode.OldAddon || m == Game.Mode.Plugin || (m == Game.Mode.NeedsPlugin && Game.PluginAvailable);
			btnAddon.Text = m == Game.Mode.Addon ? "Remove audio add-on" : m == Game.Mode.OldAddon ? "Remove music add-on" : m == Game.Mode.Plugin ? "Switch off H5 Audio" : "Install H5 Audio";
			string linux = "";
			if (m == Game.Mode.TrackLoader || m == Game.Mode.Addon || m == Game.Mode.OldAddon || m == Game.Mode.Plugin || m == Game.Mode.NeedsPlugin)
			{
				bool? lo = Game.LinuxLaunchOptionOk(g);
				if (lo == false) linux = "  Steam launch options need: " + Game.LaunchOption;
			}
			switch (m)
			{
				case Game.Mode.TrackLoader:
					Status("Music through the H5 Track Loader. Changes take effect the next time NASCAR Heat 5 starts." + linux, linux != ""); break;
				case Game.Mode.Plugin:
					Status("Music through the H5 Audio plugin (H5 Core). Changes take effect the next time NASCAR Heat 5 starts." + linux, linux != ""); break;
				case Game.Mode.NeedsPlugin:
					Status("Your songs won't play yet: click \"Install H5 Audio\" (an H5 Core plugin).", true); break;
				case Game.Mode.Addon:
					Status("Music through the old audio add-on. It sets up its own mod loader, which H5 Core replaces: remove it (your songs are kept), install H5 Core, then open this program again." + linux, true); break;
				case Game.Mode.OldAddon:
					Status("An older music add-on is installed. Remove it (its winhttp.dll, doorstop_config.ini and H5MusicLoader folder), install H5 Core, then open this program again.", true); break;
				case Game.Mode.OldTrackLoader:
					Status("Your songs won't play: this game has an older H5 Track Loader without music and no H5 Core. Install H5 Core (it keeps your loader), then open this program again.", true); break;
				case Game.Mode.Foreign:
					Status("Another mod loader (winhttp.dll / doorstop_config.ini) is in the game folder - your songs need H5 Core.", true); break;
				default:
					Status("NASCAR Heat 5 has no H5 Core yet: install H5 Core (NH5 Mod Manager > Mods Folder > Install H5 Core, or the H5 Core Standalone installer), then open this program again.", true); break;
			}
			songs = Store.Load(g);
			foreach (Song s in songs.Where(x => x.Kind == "user" && !Covers.Has(g, x.File)))
			{
				string f = Path.Combine(Store.Dir(g), s.File);
				if (File.Exists(f)) Covers.Make(g, s.File, f);
			}
			Fill();
			dirty = false;
			if (m == Game.Mode.TrackLoader || m == Game.Mode.Plugin || m == Game.Mode.NeedsPlugin) StartHeat5Covers(g);
		}

		// Heat 5's own songs: the covers that come with this program go into the game when it is set up (and any still missing later)
		void StartHeat5Covers(string g)
		{
			int n = Heat5Covers.Install(g, songs.Where(x => x.Kind == "heat5" && x.Title != ""));
			if (n > 0) { Fill(); Progress("Album covers added for " + n + " of Heat 5's songs."); }
		}

		// a progress note after the status line's own text (its colour kept)
		string statusBase = "";
		void Progress(string note) { lblStatus.Text = statusBase + (statusBase != "" ? "   " : "") + note; }

		// the add-on's songs, after the H5 Track Loader took over: offer to move them to its music folder
		void MaybeMoveAddonSongs(string g, Game.Mode m)
		{
			string from = Path.Combine(Path.Combine(g, Game.ADDON), "music"), to = Path.Combine(Path.Combine(g, "H5TrackLoader"), "music");
			if (!File.Exists(Path.Combine(from, "music.txt"))) from = Path.Combine(Path.Combine(g, Game.OLD_ADDON), "music");
			if ((m != Game.Mode.TrackLoader && m != Game.Mode.Plugin && m != Game.Mode.NeedsPlugin) || !File.Exists(Path.Combine(from, "music.txt")) || File.Exists(Path.Combine(to, "music.txt"))) return;
			if (MessageBox.Show(this, "Your songs now play from H5TrackLoader\\music. Move them there from the old audio add-on?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
			Directory.CreateDirectory(to);
			foreach (string f in Directory.GetFiles(from))
				if (Path.GetFileName(f) != "heat5_songs.txt") File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
		}

		void AddonInstalledMessage(string g, string msg)
		{
			if (!Game.IsWindows && Game.LinuxLaunchOptionOk(g) != true)
			{
				msg += "\n\nOn Linux / Steam Deck, Steam has to load it: in Steam, right-click NASCAR Heat 5 > Properties > Launch Options, and enter:\n\n" + Game.LaunchOption + "\n\n(copied to the clipboard)";
				try { Clipboard.SetText(Game.LaunchOption); } catch { }
			}
			MessageBox.Show(this, msg, Text);
		}

		readonly HashSet<string> pluginAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);



		void ToggleAddon()
		{
			if (game == null) return;
			try
			{
				Game.Mode m = Game.Detect(game);
				if (m == Game.Mode.Addon)
				{
					var r = MessageBox.Show(this, "Remove the old audio add-on (music and spotters) from NASCAR Heat 5?\n\nYes = remove it and keep your songs and spotters for later\nNo = remove it and delete them too", Text, MessageBoxButtons.YesNoCancel);
					if (r == DialogResult.Cancel) return;
					Game.RemoveAddon(game, r == DialogResult.Yes);
					Game.SetAddonRemovedByUser(game, true);
					MessageBox.Show(this, "The audio add-on is removed. Install H5 Core (NH5 Mod Manager > Mods Folder > Install H5 Core, or the H5 Core Standalone installer), then open this program again: it adds the H5 Audio plugin and moves your songs over.", Text);
				}
				else if (m == Game.Mode.OldAddon)
				{
					Game.RemoveOldAddon(game);
					MessageBox.Show(this, "The old music add-on is removed; your songs are kept. Install H5 Core (NH5 Mod Manager > Mods Folder > Install H5 Core, or the H5 Core Standalone installer), then open this program again.", Text);
				}
				else if (m == Game.Mode.Plugin)
				{
					Game.SwitchOffPlugin(game);
					MessageBox.Show(this, "H5 Audio is switched off (Mods\\_" + Game.PLUGIN_MOD + "). H5 Core takes it out the next time NASCAR Heat 5 starts; your songs are kept.", Text);
				}
				else if (m == Game.Mode.NeedsPlugin)
				{
					Game.InstallPlugin(game);
					MessageBox.Show(this, "The H5 Audio plugin is now in " + Path.Combine("Mods", Game.PLUGIN_MOD) + ". H5 Core puts it in place the next time NASCAR Heat 5 starts.", Text);
				}
			}
			catch (Exception ex) { MessageBox.Show(this, "Could not change it: " + ex.Message, Text); }
			LoadGame(game);
		}


		void Status(string s, bool warn) { lblStatus.Text = statusBase = s; lblStatus.ForeColor = warn ? WARN : GOOD; }

		void Dirty() { dirty = true; Text = "Heat 5 Music Manager *"; }

		// asks GitHub on a background thread; the answer comes back to the window
		void CheckUpdates()
		{
			btnUpdate.Enabled = false;
			btnUpdate.Text = "Checking...";
			var t = new System.Threading.Thread(() =>
			{
				string name = null, page = null, err = null; Version latest = null;
				try { latest = Updates.Latest(out name, out page); }
				catch (Exception ex) { err = ex.Message; }
				try { BeginInvoke((Action)(() => UpdateAnswer(latest, name, page, err))); } catch { }
			});
			t.IsBackground = true;
			t.Start();
		}

		void UpdateAnswer(Version latest, string name, string page, string err)
		{
			btnUpdate.Enabled = true;
			btnUpdate.Text = "Check for updates";
			Version cur = Updates.Current;
			if (err != null)
			{
				MessageBox.Show(this, "Couldn't check for updates (" + err + ").\n\nThe releases are on https://github.com/" + Updates.REPO + "/releases",
					Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
				return;
			}
			if (!Updates.Newer(latest, cur))
			{
				MessageBox.Show(this, "You have the newest version (" + Updates.Short(cur) + ").", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
				return;
			}
			var r = MessageBox.Show(this, (string.IsNullOrEmpty(name) ? "Version " + Updates.Short(latest) : name) + " is out (you have " + Updates.Short(cur) + ").\n\n" +
				"Open its download page? Download the zip, close this program and unpack the new version over this one: your songs are kept.",
				Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
			if (r != DialogResult.Yes) return;
			try
			{
				if (Game.IsWindows) Process.Start(page);
				else Process.Start("xdg-open", "\"" + page + "\"");
			}
			catch (Exception ex) { MessageBox.Show(this, "Couldn't open the browser (" + ex.Message + "). The page is " + page, Text); }
		}

		string UseText(Song s)
		{
			if (s.Kind != "user") return "";
			return s.Replaces == null ? ADD : "Replaces: " + s.Replaces;
		}

		Font boldFont;
		void Fill()
		{
			int sel = grid.SelectedRows.Count == 1 ? grid.SelectedRows[0].Index : -1;
			int top = grid.FirstDisplayedScrollingRowIndex;
			filling = true;
			try
			{
				grid.Rows.Clear();
				foreach (Image old in thumbs) old.Dispose();
				thumbs.Clear();
				Image note = Note(P(THUMB));
				thumbs.Add(note);
				if (boldFont == null) boldFont = new Font(grid.Font, FontStyle.Bold);
				foreach (Song s in songs)
				{
					Image c = CoverImage(s);
					Image th = note;
					if (c != null) { th = Thumb(c, P(THUMB)); thumbs.Add(th); }
					int i = grid.Rows.Add(s.On, th, s.Title, s.Artist, s.Album, s.Source, UseText(s));
					DataGridViewRow r = grid.Rows[i];
					r.Tag = s;
					r.Height = P(ROW);
					if (s.Kind == "user") r.Cells[2].Style.Font = boldFont;
					if (!s.On) r.DefaultCellStyle.ForeColor = DIM;
				}
				grid.ClearSelection();
				if (top >= 0 && top < grid.Rows.Count) try { grid.FirstDisplayedScrollingRowIndex = top; } catch { }
				SyncAll();
			}
			finally { filling = false; }
			if (sel >= 0 && sel < grid.Rows.Count) SelectRow(sel); else ShowSelected();
		}

		// "Heat 5 / mod songs on" ticked when all of them are on
		void SyncAll()
		{
			bool was = filling;
			filling = true;
			try { var other = songs.Where(x => x.Kind != "user").ToList(); chkAll.Checked = other.Count == 0 || other.All(x => x.On); }
			finally { filling = was; }
		}

		void SelectRow(int i)
		{
			if (i < 0 || i >= grid.Rows.Count) return;
			bool was = filling;
			filling = true;
			try
			{
				grid.ClearSelection();
				grid.CurrentCell = grid.Rows[i].Cells[2];
				grid.Rows[i].Selected = true;
				if (i < grid.FirstDisplayedScrollingRowIndex || i >= grid.FirstDisplayedScrollingRowIndex + grid.DisplayedRowCount(false)) try { grid.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 2); } catch { }
			}
			finally { filling = was; }
			ShowSelected();
		}

		Song Selected { get { return grid.SelectedRows.Count == 1 ? grid.SelectedRows[0].Tag as Song : null; } }

		void ShowSelected()
		{
			bool was = filling;
			filling = true;
			try { ShowSelectedNow(); }
			finally { filling = was; }
		}

		void ShowSelectedNow()
		{
			Song s = Selected;
			bool user = s != null && s.Kind == "user";
			txtArtist.Enabled = txtTitle.Enabled = txtAlbum.Enabled = cmbUse.Enabled = btnRemove.Enabled = user;
			btnCover.Enabled = s != null && Covers.NameFor(s) != null;
			Image old = picCover.Image;
			Image ci = s == null ? null : CoverImage(s);
			picCover.Image = ci != null ? Thumb(ci, picCover.Width) : Note(picCover.Width);
			if (old != null) old.Dispose();
			txtArtist.Text = s == null ? "" : s.Artist;
			txtTitle.Text = s == null ? "" : s.Title;
			txtAlbum.Text = s == null ? "" : s.Album;
			cmbUse.Items.Clear();
			if (user)
			{
				cmbUse.Items.Add(ADD);
				foreach (Song h in songs.Where(x => x.Kind == "heat5")) cmbUse.Items.Add("Replace: " + h.Title + (h.Artist != "" ? " (" + h.Artist + ")" : ""));
				cmbUse.SelectedIndex = s.Replaces == null ? 0 : Math.Max(0, songs.Where(x => x.Kind == "heat5").ToList().FindIndex(x => string.Equals(x.Title, s.Replaces, StringComparison.OrdinalIgnoreCase)) + 1);
			}
		}

		void EditSelected()
		{
			if (filling) return;
			Song s = Selected;
			if (s == null || s.Kind != "user") return;
			s.Artist = txtArtist.Text; s.Title = txtTitle.Text; s.Album = txtAlbum.Text;
			var heat5 = songs.Where(x => x.Kind == "heat5").ToList();
			string rep = cmbUse.SelectedIndex <= 0 ? null : heat5[cmbUse.SelectedIndex - 1].Title;
			if (rep != null && songs.Any(x => x != s && x.Kind == "user" && string.Equals(x.Replaces, rep, StringComparison.OrdinalIgnoreCase)))
			{
				MessageBox.Show(this, "Another of your songs already replaces \"" + rep + "\".", Text);
				filling = true; cmbUse.SelectedIndex = s.Replaces == null ? 0 : heat5.FindIndex(x => x.Title == s.Replaces) + 1; filling = false;
				return;
			}
			s.Replaces = rep;
			DataGridViewRow it = grid.SelectedRows[0];
			it.Cells[2].Value = s.Title; it.Cells[3].Value = s.Artist; it.Cells[4].Value = s.Album; it.Cells[6].Value = UseText(s);
			Dirty();
		}

		void AddSongs()
		{
			if (game == null) { PickGame(); if (game == null) return; }
			using (var d = new OpenFileDialog { Multiselect = true, Title = "Songs to add",
				Filter = "Music (mp3, ogg, wav, flac, aiff)|*.mp3;*.ogg;*.wav;*.flac;*.aif;*.aiff;*.MP3;*.OGG;*.WAV;*.FLAC|All files|*.*" })
			{
				if (d.ShowDialog(this) != DialogResult.OK) return;
				int n = 0;
				foreach (string f in d.FileNames)
				{
					try
					{
						var s = new Song { Kind = "user", On = true };
						Tags.Read(f, s);
						s.File = Store.Import(game, f);
						Covers.Make(game, s.File, f);
						songs.Add(s);
						n++;
					}
					catch (Exception ex) { MessageBox.Show(this, Path.GetFileName(f) + ": " + ex.Message, Text); }
				}
				Fill();
				if (n > 0)
				{
					SelectRow(grid.Rows.Count - 1);
					Dirty();
				}
			}
		}

		void RemoveSelected()
		{
			Song s = Selected;
			if (s == null || s.Kind != "user") return;
			if (MessageBox.Show(this, "Remove \"" + s.Title + "\" and delete its copy in the game's music folder?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
			// only a plain file name inside the music folder (music.txt is a text file anyone can edit)
			if (!string.IsNullOrEmpty(s.File) && Path.GetFileName(s.File) == s.File && s.File != "." && s.File != "..")
				try { File.Delete(Path.Combine(Store.Dir(game), s.File)); } catch { }
			Covers.Remove(game, s.File);
			songs.Remove(s);
			Fill();
			Dirty();
		}

		// a picture of your own for the selected song (or no cover: the game shows its music note)
		void PickCover()
		{
			Song s = Selected;
			if (s == null || Covers.NameFor(s) == null || game == null) return;
			string cn = Covers.NameFor(s);
			if (Covers.Has(game, cn))
			{
				var r = MessageBox.Show(this, "\"" + s.Title + "\" has a cover.\n\nYes = pick another picture\nNo = no cover (the game shows its music note)", Text, MessageBoxButtons.YesNoCancel);
				if (r == DialogResult.Cancel) return;
				if (r == DialogResult.No) { Covers.Remove(game, cn); Fill(); return; }
			}
			using (var d = new OpenFileDialog { Title = "Album cover for " + s.Title, Filter = "Pictures (jpg, png, bmp)|*.jpg;*.jpeg;*.png;*.bmp;*.JPG;*.JPEG;*.PNG;*.BMP|All files|*.*" })
			{
				if (d.ShowDialog(this) != DialogResult.OK) return;
				try { using (Image im = Image.FromFile(d.FileName)) Covers.Save(game, cn, im); }
				catch (Exception ex) { MessageBox.Show(this, "That picture could not be read: " + ex.Message, Text); return; }
			}
			Fill();
			Status("Cover saved for \"" + s.Title + "\". It shows in the game the next time NASCAR Heat 5 starts.", false);
		}

		// songs with no cover or no album name: looked up online, after asking
		bool finding;
		void FindMissingCovers()
		{
			if (game == null || finding) return;
			string g = game;
			// a copy: edits meanwhile don't change what is looked up
			var need = songs.Where(x => Covers.NameFor(x) != null && x.Title.Trim() != "" && x.Artist.Trim() != "" && (!Covers.Has(g, Covers.NameFor(x)) || x.Album.Trim() == ""))
				.Select(x => new Song { Kind = x.Kind, File = x.File, Artist = x.Artist, Title = x.Title, Album = x.Album }).ToList();
			int noCover = need.Count(x => !Covers.Has(g, Covers.NameFor(x))), noAlbum = need.Count(x => x.Album.Trim() == "");
			if (need.Count == 0) { MessageBox.Show(this, "Every song already has a cover and an album name.", Text); return; }
			if (MessageBox.Show(this, noCover + " songs have no cover and " + noAlbum + " have no album name. Look them up online?\n\nThis asks Apple's iTunes and MusicBrainz, sending only each song's artist and title. It takes a few seconds a song.",
				Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
			finding = true;
			btnFind.Enabled = false;
			var th = new System.Threading.Thread(() =>
			{
				int n = 0, got = 0, failed = 0;
				var albums = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (Song s in need)
				{
					string album;
					try
					{
						if (OnlineCovers.Find(g, s, !Covers.Has(g, Covers.NameFor(s)), out album)) got++;
						if (album != "" && s.Album.Trim() == "") albums[Covers.NameFor(s)] = album;
					}
					catch { failed++; }
					n++;
					int a = albums.Count;
					try { BeginInvoke((Action)(() => { if (g == game) Progress("Looking up covers and albums: " + n + " of " + need.Count + " (" + got + " covers, " + a + " albums found)"); })); } catch { }
				}
				string saveErr = null;
				try { Albums.Add(g, albums); } catch (Exception ex) { saveErr = ex.Message; }
				try
				{
					BeginInvoke((Action)(() =>
					{
						finding = false;
						btnFind.Enabled = true;
						if (g != game) return;
						bool mine = false;
						foreach (Song s in songs)
						{
							string k = Covers.NameFor(s), al;
							if (k == null || s.Album.Trim() != "" || !albums.TryGetValue(k, out al)) continue;
							Song was = need.FirstOrDefault(x => Covers.NameFor(x) == k);
							if (was == null || was.Artist != s.Artist || was.Title != s.Title) continue;      // edited meanwhile: that album was for the old name
							s.Album = al;
							if (s.Kind == "user") mine = true;
						}
						Fill();
						if (mine) Dirty();      // your songs keep their album in music.txt: saved with Save
						Progress("Found online: " + got + " covers and " + albums.Count + " album names" + (failed > 0 ? " (" + failed + " songs could not be looked up - no connection?)" : "") + "."
							+ (mine ? " Press Save to put the album names into your songs." : "") + " Covers show in the game the next time NASCAR Heat 5 starts."
							+ (saveErr != null ? " (The album list could not be saved: " + saveErr + ")" : ""));
					}));
				}
				catch { }
			}) { IsBackground = true };
			th.Start();
		}

		void OpenFolder()
		{
			if (game == null) return;
			string d = Store.Dir(game);
			Directory.CreateDirectory(d);
			try { Process.Start(Game.IsWindows ? "explorer.exe" : "xdg-open", "\"" + d + "\""); } catch { }
		}

		bool Save()
		{
			if (game == null) return false;
			try
			{
				Store.Save(game, songs);
				dirty = false;
				Text = "Heat 5 Music Manager";
				int on = songs.Count(x => x.On);
				Status("Saved: " + on + " of " + songs.Count + " songs on. They play the next time NASCAR Heat 5 starts.", false);
				return true;
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "Could not save: " + ex.Message, Text);
				return false;
			}
		}
	}

	public static class Program
	{
		[System.Runtime.InteropServices.DllImport("user32.dll")]
		static extern bool SetProcessDPIAware();

		[STAThread]
		public static void Main()
		{
			if (Game.IsWindows) try { SetProcessDPIAware(); } catch { }      // drawn at the screen's real size, not stretched (blurry)
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			Application.Run(new MainForm());
		}
	}
}
