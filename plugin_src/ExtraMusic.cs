// 2026-12-03, first part of the track loader: the older Heat games' songs in Heat 5's music rotation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using HarmonyLib;
using UnityEngine;

namespace H5Audio
{
	public class ExtraMusicPump : MonoBehaviour
	{
		private void Update()
		{
			ExtraMusic.Pump();
		}

		// 2026-12-03 (the music jumped in volume for a second on quit): Heat 5 stops its own songs on quit; an
		// extra song is a Core stream that played on while FMOD tore the music bus down (its volume / snapshot gone) -> stopped first
		private void OnApplicationQuit()
		{
			ExtraMusic.StopAll();
		}

		private void OnDestroy()
		{
			ExtraMusic.StopAll();
		}
	}

	public static class ExtraMusic
	{
		private const string PFX = "h5tl:music/";

		private class Song
		{
			public string file;
			public FMOD.Sound sound;
			public FMOD.Channel ch;
			public bool hasSound, hasCh, paused, startPending, stopPending, stopped;
			public float vol = 1f;
		}

		// one extra song: the player's own (music/music.txt, written by the Heat 5 Music Manager)
		private class Extra
		{
			public string path, artist, title, album, copyright, key, replaces;
			public bool user;
		}

		private static string s_root;
		private static readonly List<Extra> s_songs = new List<Extra>();
		private static readonly Set<string> s_off = new Set<string>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<object, Song> s_ev = new Dictionary<object, Song>();
		private static Type s_tEv, s_tInfo, s_tPlay;
		private static FieldInfo s_fPlaybackEvent;
		private static FMOD.Studio.Bus s_bus;
		private static bool s_busTried;
		private static GameObject s_pump;

		public static void Install(Harmony h, string dir)
		{
			s_root = dir;
			// NASCAR Heat Ultra's songs from the older Heat games (H5TrackLoader\ultra\music\music.txt: file|artist|title|album|copyright|game);
			// off with ultra\ultra_settings.txt extra_music = 0 (2026-12-14: was only in the track loader's ExtraMusic)
			bool ultra = true;
			string cfg = Path.Combine(Path.Combine(dir, "ultra"), "ultra_settings.txt");
			if (File.Exists(cfg))
			{
				foreach (string raw in File.ReadAllLines(cfg))
				{
					string l = raw.Trim();
					int eq = l.IndexOf('=');
					if (!l.StartsWith("#") && eq > 0 && l.Substring(0, eq).Trim().ToLowerInvariant() == "extra_music" && l.Substring(eq + 1).Trim() == "0")
						ultra = false;
				}
			}
			string udir = Path.Combine(Path.Combine(dir, "ultra"), "music");
			if (ultra)
			{
				foreach (string[] f in Lines(Path.Combine(udir, "music.txt")))
				{
					if (f.Length >= 3 && File.Exists(Path.Combine(udir, f[0])))
						s_songs.Add(new Extra { path = Path.Combine(udir, f[0]), artist = f[1], title = f[2], album = Get(f, 3), copyright = Get(f, 4), key = "ultra:" + f[0] });
				}
			}
			// the player's own songs + switched-off songs (2026-12-03, the Heat 5 Music Manager): music/music.txt
			// on|file|artist|title|album|add or replace:<Heat 5 song title>; music/off.txt: heat5:<title>, one per line
			string mdir = Path.Combine(dir, "music");
			foreach (string[] f in Lines(Path.Combine(mdir, "music.txt")))
			{
				if (f.Length >= 4 && f[0].Trim() == "1" && File.Exists(Path.Combine(mdir, f[1])))
				{
					string mode = Get(f, 5).Trim();
					s_songs.Add(new Extra { path = Path.Combine(mdir, f[1]), artist = f[2], title = f[3], album = Get(f, 4), copyright = "", key = "user:" + f[1], user = true,
						replaces = mode.StartsWith("replace:", StringComparison.OrdinalIgnoreCase) ? mode.Substring(8).Trim() : null });
				}
			}
			foreach (string[] f in Lines(Path.Combine(mdir, "off.txt")))
			{
				s_off.Add(string.Join("|", f).Trim());
			}
			s_songs.RemoveAll(x => s_off.Contains(x.key));
			s_tPlay = AccessTools.TypeByName("MGI.AudioSystem.MGIMusicPlayer");
			s_tEv = AccessTools.TypeByName("MGI.AudioSystem.MGIAudioEvent");
			s_tInfo = s_tPlay == null ? null : s_tPlay.GetNestedType("MusicInfo", BindingFlags.Public | BindingFlags.NonPublic);
			if ((s_songs.Count == 0 && s_off.Count == 0) || s_tPlay == null || s_tEv == null || s_tInfo == null)
			{
				Entrypoint.Log("extra music: off (" + s_songs.Count + " songs; music player types " + (s_tPlay != null) + "/" + (s_tEv != null) + "/" + (s_tInfo != null) + ")");
				return;
			}
			s_fPlaybackEvent = AccessTools.Field(s_tEv, "PlaybackEvent");
			h.Patch(AccessTools.Constructor(s_tPlay, new Type[] { typeof(List<string>), typeof(string) }), null, new HarmonyMethod(typeof(ExtraMusic), "AfterPlayerCtor"));
			Pre(h, "CreateInstance", "CreateInstancePre");
			Pre(h, "DestroyInstance", "DestroyPre");
			Pre(h, "Play", "PlayPre");
			Pre(h, "Restart", "RestartPre");
			Pre(h, "Stop", "StopPre");
			Pre(h, "Pause", "PausePre");
			Pre(h, "set_volume", "SetVolumePre");
			Pre(h, "get_volume", "GetVolumePre");
			Pre(h, "get_isPlaying", "IsPlayingPre");
			Pre(h, "get_isReallyPlaying", "IsPlayingPre");
			Pre(h, "get_HasInstance", "HasInstancePre");
			// stop the extra songs before Heat 5's audio / FMOD shut down on quit (whichever runs first)
			foreach (string tn in new[] { "MGI.AudioSystem.MGIAudio", "FMODUnity.RuntimeManager" })
			{
				Type qt = AccessTools.TypeByName(tn);
				foreach (string mn in new[] { "OnApplicationQuit", "OnDestroy", "OnDisable" })
				{
					MethodInfo qm = qt == null ? null : AccessTools.Method(qt, mn);
					if (qm != null && qm.DeclaringType == qt)
					{
						try { h.Patch(qm, new HarmonyMethod(typeof(ExtraMusic), "StopAll")); } catch (Exception) { }
					}
				}
			}
			Entrypoint.Log("extra music: " + s_songs.Count + " extra songs (" + s_songs.FindAll(x => x.user).Count + " your own), " + s_off.Count + " songs switched off");
		}

		private static IEnumerable<string[]> Lines(string file)
		{
			if (!File.Exists(file)) yield break;
			foreach (string raw in File.ReadAllLines(file))
			{
				string l = raw;
				if (l.Trim().Length == 0 || l.TrimStart().StartsWith("#")) continue;
				yield return l.Split('|');
			}
		}

		private static string Get(string[] f, int i)
		{
			return i < f.Length ? f[i] : "";
		}

		private static void Pre(Harmony h, string name, string pre)
		{
			MethodInfo m = AccessTools.Method(s_tEv, name);
			if (m == null)
			{
				Entrypoint.Log("extra music: MGIAudioEvent." + name + " not found");
				return;
			}
			h.Patch(m, new HarmonyMethod(typeof(ExtraMusic), pre));
		}

		// the player's playlist: Heat 5's songs (already shuffled by its constructor) minus the ones switched off, a "replace" song in the
		// place of the Heat 5 song it replaces, the other extra songs at random places. Never empty (the player's next-song step divides
		// by the count): with every song off, Heat 5's own stay.
		private static object Info(string artist, string title, string album, string copyright, string path)
		{
			object info = Activator.CreateInstance(s_tInfo);
			s_tInfo.GetField("artist").SetValue(info, artist ?? "");
			s_tInfo.GetField("song_title").SetValue(info, title ?? "");
			s_tInfo.GetField("album_title").SetValue(info, album ?? "");
			s_tInfo.GetField("copyright_holder").SetValue(info, copyright ?? "");
			s_tInfo.GetField("fmod_path").SetValue(info, path);
			return info;
		}

		private static void AfterPlayerCtor(object __instance)
		{
			try
			{
				IList pl = (IList)AccessTools.Field(s_tPlay, "m_playlist").GetValue(__instance);
				FieldInfo ft = s_tInfo.GetField("song_title"), fa = s_tInfo.GetField("artist");
				var orig = new List<object>();
				foreach (object o in pl) orig.Add(o);
				// Heat 5's own songs, for the Music Manager's list
				try
				{
					Directory.CreateDirectory(Path.Combine(s_root, "music"));
					var names = new List<string> { "# Heat 5's own songs (artist|title), written by the H5 Track Loader at game start - read by the Heat 5 Music Manager" };
					foreach (object o in orig) names.Add(fa.GetValue(o) + "|" + ft.GetValue(o));
					File.WriteAllLines(Path.Combine(Path.Combine(s_root, "music"), "heat5_songs.txt"), names.ToArray());
				}
				catch
				{
				}
				var result = new List<object>();
				foreach (object o in orig)
				{
					string title = ((string)ft.GetValue(o) ?? "").Trim();
					Extra rep = s_songs.Find(x => x.replaces != null && string.Equals(x.replaces, title, StringComparison.OrdinalIgnoreCase));
					if (rep != null)
					{
						result.Add(Info(rep.artist, rep.title, rep.album, rep.copyright, PFX + s_songs.IndexOf(rep)));
					}
					else if (!s_off.Contains("heat5:" + title))
					{
						result.Add(o);
					}
				}
				foreach (Extra x in s_songs)
				{
					if (x.replaces != null && result.Exists(o => (string)s_tInfo.GetField("fmod_path").GetValue(o) == PFX + s_songs.IndexOf(x)))
					{
						continue;
					}
					result.Insert(UnityEngine.Random.Range(0, result.Count + 1), Info(x.artist, x.title, x.album, x.copyright, PFX + s_songs.IndexOf(x)));
				}
				if (result.Count == 0)
				{
					Entrypoint.Log("extra music: every song is switched off - Heat 5's own songs stay");
					result = orig;
				}
				pl.Clear();
				foreach (object o in result) pl.Add(o);
				Entrypoint.Log("extra music: playlist " + pl.Count + " songs (Heat 5's own " + orig.Count + ")");
				if (s_pump == null)
				{
					s_pump = new GameObject("H5TL_ExtraMusic");
					UnityEngine.Object.DontDestroyOnLoad(s_pump);
					s_pump.AddComponent<ExtraMusicPump>();
				}
			}
			catch (Exception e)
			{
				Entrypoint.Log("extra music: playlist not changed: " + e.Message);
			}
		}

		private static FMOD.ChannelGroup Group()
		{
			FMOD.Studio.System sys = FMODUnity.RuntimeManager.StudioSystem;
			if (!s_busTried)
			{
				s_busTried = true;
				string path = null;
				try
				{
					Type ta = AccessTools.TypeByName("MGI.AudioSystem.MGIAudio");
					UnityEngine.Object a = UnityEngine.Object.FindObjectOfType(ta);
					Array mixers = (Array)AccessTools.Field(ta, "Mixers").GetValue(a);
					object mi = mixers.GetValue(0);      // Mixer.MUSIC
					path = (string)mi.GetType().GetField("FMOD_Bus").GetValue(mi);
				}
				catch (Exception e)
				{
					Entrypoint.Log("extra music: music bus not found (" + e.Message + ") - master");
				}
				if (path != null && sys.getBus(path, out s_bus) == FMOD.RESULT.OK)
				{
					s_bus.lockChannelGroup();
					sys.flushCommands();
					Entrypoint.Log("extra music: on Heat 5's music bus " + path);
				}
			}
			FMOD.ChannelGroup cg;
			if (s_bus.isValid() && s_bus.getChannelGroup(out cg) == FMOD.RESULT.OK)
			{
				return cg;
			}
			FMODUnity.RuntimeManager.LowlevelSystem.getMasterChannelGroup(out cg);
			return cg;
		}

		private static void Raise(object ev, int type)
		{
			Delegate d = s_fPlaybackEvent == null ? null : (Delegate)s_fPlaybackEvent.GetValue(ev);
			if (d != null)
			{
				Type et = s_tEv.GetNestedType("PlaybackEventType", BindingFlags.Public | BindingFlags.NonPublic);
				d.DynamicInvoke(Enum.ToObject(et, type));
			}
		}

		private static void Release(Song s)
		{
			if (s.hasCh) { s.ch.stop(); s.hasCh = false; }
			if (s.hasSound) { s.sound.release(); s.hasSound = false; }
		}

		private static bool CreateInstancePre(object __instance, string fmod_path)
		{
			Song old;
			if (s_ev.TryGetValue(__instance, out old))
			{
				Release(old);
				s_ev.Remove(__instance);
			}
			if (fmod_path == null || !fmod_path.StartsWith(PFX))
			{
				return true;
			}
			try
			{
				AccessTools.Method(s_tEv, "DestroyInstance").Invoke(__instance, null);     // a real song still held
			}
			catch
			{
			}
			int si;
			Song s = new Song { file = fmod_path.Substring(PFX.Length) };
			if (int.TryParse(s.file, out si) && si >= 0 && si < s_songs.Count) s.file = s_songs[si].path;
			FMOD.RESULT r = FMODUnity.RuntimeManager.LowlevelSystem.createStream(s.file, FMOD.MODE.CREATESTREAM | FMOD.MODE._2D | FMOD.MODE.LOOP_OFF | FMOD.MODE.ACCURATETIME, out s.sound);
			s.hasSound = r == FMOD.RESULT.OK;
			if (!s.hasSound)
			{
				Entrypoint.Log("extra music: " + s.file + " not opened: " + r);
			}
			s_ev[__instance] = s;
			return false;
		}

		private static bool DestroyPre(object __instance)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			Release(s);
			s_ev.Remove(__instance);
			return false;
		}

		private static bool PlayPre(object __instance)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			if (s.hasCh)
			{
				// Play() on a paused / playing song = resume (the player's Play after Pause), not a restart
				s.paused = false;
				s.ch.setPaused(false);
				return false;
			}
			return Start(s);
		}

		private static bool RestartPre(object __instance)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			if (s.hasCh) { s.ch.stop(); s.hasCh = false; }
			return Start(s);
		}

		private static bool Start(Song s)
		{
			if (s.hasSound && FMODUnity.RuntimeManager.LowlevelSystem.playSound(s.sound, Group(), true, out s.ch) == FMOD.RESULT.OK)
			{
				s.hasCh = true;
				s.ch.setVolume(s.vol);
				s.ch.setPaused(s.paused);
			}
			s.stopped = false;
			s.startPending = true;      // raised from the pump next frame, like FMOD's own (queued) callbacks
			return false;
		}

		private static bool StopPre(object __instance)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			if (s.hasCh) { s.ch.stop(); s.hasCh = false; }
			if (!s.stopped) s.stopPending = true;
			return false;
		}

		private static bool PausePre(object __instance, bool p)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			s.paused = p;
			if (s.hasCh) s.ch.setPaused(p);
			return false;
		}

		private static bool SetVolumePre(object __instance, float value)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			s.vol = value;
			if (s.hasCh) s.ch.setVolume(value);
			return false;
		}

		private static bool GetVolumePre(object __instance, ref float __result)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			__result = s.vol;
			return false;
		}

		private static bool IsPlayingPre(object __instance, ref bool __result)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			bool pl = false;
			if (s.hasCh) s.ch.isPlaying(out pl);
			__result = pl;
			return false;
		}

		private static bool HasInstancePre(object __instance, ref bool __result)
		{
			Song s;
			if (!s_ev.TryGetValue(__instance, out s)) return true;
			__result = true;
			return false;
		}

		public static void StopAll()
		{
			foreach (Song s in s_ev.Values)
			{
				try
				{
					if (s.hasCh)
					{
						s.ch.setVolume(0f);
						s.ch.stop();
						s.hasCh = false;
					}
				}
				catch
				{
				}
			}
		}

		// once a frame: deferred STARTED, the end of a song (-> STOPPED: the player queues the next one), Stop() -> STOPPED
		public static void Pump()
		{
			if (s_ev.Count == 0) return;
			foreach (KeyValuePair<object, Song> kv in new List<KeyValuePair<object, Song>>(s_ev))
			{
				Song s = kv.Value;
				try
				{
					if (s.startPending)
					{
						s.startPending = false;
						Raise(kv.Key, 0);
					}
					if (s.hasCh && !s.paused)
					{
						bool pl;
						if (s.ch.isPlaying(out pl) != FMOD.RESULT.OK || !pl)
						{
							s.hasCh = false;
							s.stopPending = true;
						}
					}
					if (s.stopPending)
					{
						s.stopPending = false;
						s.stopped = true;
						Raise(kv.Key, 1);
					}
				}
				catch (Exception e)
				{
					Entrypoint.Log("extra music: " + e.Message);
				}
			}
		}
	}
}
