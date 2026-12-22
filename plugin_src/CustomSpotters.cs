// 2026-12-04, first part of the track loader. Custom spotters from audio files (see the note there).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using HarmonyLib;
using MGI.AudioSystem;
using MGI.AudioSystem.SerializableTypes;

namespace H5Audio
{
	public static class CustomSpotters
	{
		private class Spot
		{
			public string id;
			public string name;
			public string dir;
			public readonly Dictionary<string, List<string>> clips = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
			public readonly List<string> fallback = new List<string>();   // spotter.txt "fallback = <spotter folder or Heat 5 spotter id>, ..."
			public string bank;                                           // the bank loaded with it (a Heat 5 fallback spotter's)
		}

		private static readonly List<Spot> s_spots = new List<Spot>();
		private static readonly Dictionary<string, FMOD.Sound> s_sounds = new Dictionary<string, FMOD.Sound>();
		private static readonly System.Random s_rng = new System.Random();
		private static readonly string[] EXT = new string[] { ".ogg", ".wav", ".mp3", ".flac", ".aiff", ".aif" };
		private static FieldInfo f_sel, f_burn, f_path, f_evt;
		private static MethodInfo m_isRoad, m_rc, m_evs;
		private static FMOD.Channel s_ch;
		private static bool s_hasCh;
		private static FMOD.Studio.Bus s_bus;
		private static bool s_busOk;
		private static string s_last;
		private static int s_logs;
		private static string s_root;
		private static readonly Dictionary<string, SpotterBankInfo> s_stock = new Dictionary<string, SpotterBankInfo>(StringComparer.OrdinalIgnoreCase);

		private static void Log(string s)
		{
			Entrypoint.Log("custom spotters: " + s);
		}

		public static void Install(Harmony h, string loader_dir)
		{
			string root = Path.Combine(loader_dir, "spotters");
			s_root = root;
			Type tp = typeof(MGISpotterPlayer);
			f_sel = AccessTools.Field(tp, "m_selected_spotter");
			f_burn = AccessTools.Field(tp, "m_burnout_mode");
			f_path = AccessTools.Field(tp, "m_fmod_path");
			f_evt = AccessTools.Field(tp, "m_evt");
			m_isRoad = AccessTools.Method(tp, "is_road_course");
			m_rc = AccessTools.Method(tp, "maybe_get_roadcourse_phrase");
			m_evs = AccessTools.Method(tp, "get_event_string");
			try
			{
				Directory.CreateDirectory(root);
				WritePhrases(Path.Combine(root, "heat5_phrases.txt"));
			}
			catch (Exception ex)
			{
				Log("phrase list not written: " + ex.Message);
			}
			if (Directory.Exists(root))
			{
				string[] dirs = Directory.GetDirectories(root);
				Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
				foreach (string d in dirs)
				{
					Read(d);
				}
			}
			if (s_spots.Count == 0)
			{
				Log("no spotters in " + root + " - not hooked");
				return;
			}
			if (f_sel == null || f_path == null || m_evs == null)
			{
				Log("MGISpotterPlayer fields not found - not hooked");
				return;
			}
			h.Patch(AccessTools.Method(typeof(MGIAudio), "Awake"), new HarmonyMethod(typeof(CustomSpotters), "BeforeAudioAwake"));
			h.Patch(AccessTools.Method(tp, "play_spotter_phrase"), new HarmonyMethod(typeof(CustomSpotters), "BeforePlay"));
			h.Patch(AccessTools.Method(tp, "cb_update"), new HarmonyMethod(typeof(CustomSpotters), "BeforeUpdate"));
			MethodInfo pause = AccessTools.Method(tp, "NotifyPauseStatus");
			if (pause != null)
			{
				h.Patch(pause, null, new HarmonyMethod(typeof(CustomSpotters), "AfterPause"));
			}
			MethodInfo stop = AccessTools.Method(tp, "Stop");
			if (stop != null)
			{
				h.Patch(stop, null, new HarmonyMethod(typeof(CustomSpotters), "StopSound"));
			}
			string info = "";
			foreach (Spot s in s_spots)
			{
				int n = 0;
				foreach (List<string> l in s.clips.Values) n += l.Count;
				info += " '" + s.name + "' (" + s.clips.Count + " phrases, " + n + " clips);";
			}
			Log("installed:" + info);
		}

		private static void WritePhrases(string file)
		{
			List<string> lines = new List<string> { "# Heat 5's spotter phrases (written by the H5 Track Loader at game start; the Heat 5 Spotter Manager reads it).",
				"# A spotter's clip for a phrase is <PHRASE>__<n>.<ogg|wav|mp3|flac>; a phrase with a (TAG) is played instead of the plain one",
				"# in career (CC_B / CC_C = class B / C) or with a challenge goal (CH_WIN / CH_TOP5 / CH_TOP10)." };
			Set<int> over = new Set<int>();
			try
			{
				IEnumerable l = AccessTools.Field(typeof(MGISpotterPlayer), "m_overridable_phrases").GetValue(null) as IEnumerable;
				if (l != null) foreach (object o in l) over.Add(Convert.ToInt32(o));
			}
			catch (Exception)
			{
			}
			foreach (object v in Enum.GetValues(typeof(SpotterPhraseID)))
			{
				string n = v.ToString();
				int i = Convert.ToInt32(v);
				if (n == "SP_NONE" || n == "SP_MAX" || n == "SP_CAR_FIRST" || n == "SP_CAR_LAST" || n == "SP_GOAL_ACHIEVED")
				{
					continue;
				}
				lines.Add(n);
				if (over.Contains(i))
				{
					foreach (string t in new string[] { "CC_B", "CC_C", "CH_WIN", "CH_TOP5", "CH_TOP10" })
					{
						lines.Add(n + "(" + t + ")");
					}
				}
			}
			File.WriteAllLines(file, lines.ToArray());
		}

		private static void Read(string dir)
		{
			string txt = Path.Combine(dir, "spotter.txt");
			if (!File.Exists(txt))
			{
				return;
			}
			string folder = Path.GetFileName(dir);
			Spot s = new Spot { id = "h5tl_" + folder, name = folder, dir = dir };
			bool on = true;
			foreach (string raw in File.ReadAllLines(txt))
			{
				string l = raw.Split('#')[0];
				int eq = l.IndexOf('=');
				if (eq <= 0) continue;
				string k = l.Substring(0, eq).Trim().ToLowerInvariant();
				string v = l.Substring(eq + 1).Trim();
				if (k == "name" && v.Length > 0) s.name = v;
				if (k == "on") on = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("no", StringComparison.OrdinalIgnoreCase));
				if (k == "fallback")
				{
					foreach (string f in v.Split(','))
					{
						if (f.Trim().Length > 0 && !f.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) s.fallback.Add(f.Trim());
					}
				}
			}
			if (!on)
			{
				Log("'" + s.name + "' switched off (spotter.txt on = 0)");
				return;
			}
			foreach (string f in Directory.GetFiles(dir))
			{
				string ext = Path.GetExtension(f).ToLowerInvariant();
				if (Array.IndexOf(EXT, ext) < 0) continue;
				string stem = Path.GetFileNameWithoutExtension(f);
				int cut = stem.IndexOf("__", StringComparison.Ordinal);
				string key = (cut > 0 ? stem.Substring(0, cut) : stem).Trim().ToUpperInvariant();
				List<string> l;
				if (!s.clips.TryGetValue(key, out l))
				{
					l = new List<string>();
					s.clips[key] = l;
				}
				l.Add(f);
			}
			foreach (Spot o in s_spots)
			{
				if (o.name == s.name)
				{
					s.name += " (" + folder + ")";
				}
			}
			s_spots.Add(s);
		}

		// MGIAudio.Awake builds the spotter player from SpotterBanks: our spotters join the list first
		private static void BeforeAudioAwake(MGIAudio __instance)
		{
			try
			{
				List<SpotterBankInfo> l = AccessTools.Field(typeof(MGIAudio), "SpotterBanks").GetValue(__instance) as List<SpotterBankInfo>;
				if (l == null) return;
				string bank = null;
				List<string> lines = new List<string> { "# Heat 5's own spotters: name|id|bank (written by the loader at game start; the Heat 5 Spotter Manager offers them as fall-backs)" };
				foreach (SpotterBankInfo b in l)
				{
					if (b.id != null && b.id.StartsWith("h5tl_", StringComparison.Ordinal)) return;   // already added (a second MGIAudio)
					if (bank == null || b.IsDefault) bank = b.Bank;
					if (b.id != null) { s_stock[b.id] = b; if (b.FriendlyName != null) s_stock[b.FriendlyName] = b; }
					lines.Add(b.FriendlyName + "|" + b.id + "|" + b.Bank);
				}
				try { if (s_root != null) File.WriteAllLines(Path.Combine(s_root, "heat5_spotters.txt"), lines.ToArray()); } catch (Exception) { }
				string info = "";
				foreach (Spot s in s_spots)
				{
					// a Heat 5 spotter as fall-back: its bank is the one loaded with this spotter (only the chosen spotter's bank loads per race)
					s.bank = bank;
					foreach (Spot o in Chain(s))
					{
						foreach (string f in o.fallback)
						{
							SpotterBankInfo si;
							if (Custom(f) == null && s_stock.TryGetValue(f, out si) && s.bank == bank) { s.bank = si.Bank; }
						}
					}
					if (s.fallback.Count > 0) info += " '" + s.name + "' -> " + string.Join(", ", s.fallback.ToArray()) + " (bank " + s.bank + ");";
					l.Add(new SpotterBankInfo { FriendlyName = s.name, id = s.id, Bank = s.bank, IsDLC = false, IsDefault = false, DLCUnlockKey = "" });
				}
				Log(s_spots.Count + " spotters added to the Spotter option" + (info.Length > 0 ? "; fall-backs:" + info : ""));
			}
			catch (Exception ex)
			{
				Log("spotter list failed: " + ex.Message);
			}
		}

		private static Spot Current(object player)
		{
			SpotterBankInfo sel = f_sel.GetValue(player) as SpotterBankInfo;
			if (sel == null || sel.id == null || !sel.id.StartsWith("h5tl_", StringComparison.Ordinal)) return null;
			foreach (Spot s in s_spots)
			{
				if (s.id == sel.id) return s;
			}
			return null;
		}

		private static bool Playing()
		{
			bool p = false;
			return s_hasCh && s_ch.isPlaying(out p) == FMOD.RESULT.OK && p;
		}

		private static bool BeforeUpdate(object __instance)
		{
			return Current(__instance) == null || !Playing();    // hold the phrase queue while our clip plays
		}

		private static bool BeforePlay(object __instance, SpotterPhraseID phrase)
		{
			Spot s = Current(__instance);
			if (s == null) return true;
			Current0 = s;
			try
			{
				if (f_burn != null && (bool)f_burn.GetValue(__instance)) return false;
				int p = (int)phrase;
				if (p == 0 || p == (int)SpotterPhraseID.SP_MAX) return false;
				string plain = phrase.ToString();
				if (m_isRoad != null && m_rc != null && (bool)m_isRoad.Invoke(m_isRoad.IsStatic ? null : __instance, null))
				{
					phrase = (SpotterPhraseID)m_rc.Invoke(__instance, new object[] { phrase });
				}
				string ev = (string)m_evs.Invoke(__instance, new object[] { phrase });
				string path = (string)f_path.GetValue(__instance) ?? "";
				string key = ev.StartsWith(path, StringComparison.Ordinal) ? ev.Substring(path.Length) : ev;
				object evt = f_evt == null ? null : f_evt.GetValue(__instance);
				if (evt != null)
				{
					try { AccessTools.Method(evt.GetType(), "DestroyInstance").Invoke(evt, null); } catch (Exception) { }
				}
				string file = Resolve(s, key, plain, new Set<string>());
				if (file == null)
				{
					if (s_logs++ < 40) Log(s.name + ": no clip for " + key);
					return false;
				}
				if (file.StartsWith("event:", StringComparison.Ordinal))
				{
					// a Heat 5 spotter's line (fall-back): its FMOD event, as Heat 5 plays it - cb_update waits for it the usual way
					MethodInfo ci = AccessTools.Method(evt.GetType(), "CreateInstance");
					ParameterInfo[] pi = ci.GetParameters();
					ci.Invoke(evt, pi.Length > 1 ? new object[] { file, Enum.ToObject(pi[1].ParameterType, 0) } : new object[] { file });
					AccessTools.Method(evt.GetType(), "Play").Invoke(evt, null);
				}
				else
				{
					PlayFile(file);
				}
				if (s_logs++ < 40) Log(s.name + ": " + key + " -> " + (file.StartsWith("event:", StringComparison.Ordinal) ? file : Path.GetFileName(file)));
			}
			catch (Exception ex)
			{
				Log("play failed: " + ex.Message);
			}
			return false;
		}

		private static List<string> Cands(string key, string plain)
		{
			List<string> cands = new List<string> { key.ToUpperInvariant() };
			int par = key.IndexOf('(');
			if (par > 0) cands.Add(key.Substring(0, par).ToUpperInvariant());
			if (key.StartsWith("SP_GOAL_ACHIEVED", StringComparison.Ordinal)) cands.Add(plain);
			foreach (string c in cands.ToArray())
			{
				if (c.EndsWith("_ROAD_COURSE", StringComparison.Ordinal)) cands.Add(c.Substring(0, c.Length - "_ROAD_COURSE".Length));
			}
			return cands;
		}

		private static Spot Custom(string name)
		{
			foreach (Spot o in s_spots)
			{
				if (o.id == "h5tl_" + name || Path.GetFileName(o.dir).Equals(name, StringComparison.OrdinalIgnoreCase) || o.name.Equals(name, StringComparison.OrdinalIgnoreCase)) return o;
			}
			return null;
		}

		// the spotter and the custom spotters it falls back to, in order (each once)
		private static List<Spot> Chain(Spot s)
		{
			List<Spot> r = new List<Spot> { s };
			for (int i = 0; i < r.Count; i++)
			{
				foreach (string f in r[i].fallback)
				{
					Spot o = Custom(f);
					if (o != null && !r.Contains(o)) r.Add(o);
				}
			}
			return r;
		}

		// a clip file of this spotter, else of its fall-backs (custom: their clips / fall-backs; Heat 5's: its FMOD event, when its bank is the
		// one loaded with this spotter) -> file path / "event:..." / null
		private static string Resolve(Spot s, string key, string plain, Set<string> seen)
		{
			if (!seen.Add(s.id)) return null;
			string f = Pick(s, key, plain);
			if (f != null) return f;
			foreach (string fb in s.fallback)
			{
				Spot o = Custom(fb);
				if (o != null)
				{
					f = Resolve(o, key, plain, seen);
					if (f != null) return f;
					continue;
				}
				SpotterBankInfo si;
				if (!s_stock.TryGetValue(fb, out si) || si.Bank != s.bank && (Current0 == null || si.Bank != Current0.bank)) continue;
				foreach (string c in Cands(key, plain))
				{
					string path = "event:/Raceday/spotter/" + si.id + "/" + c;
					if (MGIAudio.EventExists(path)) return path;
				}
			}
			return null;
		}

		private static Spot Current0;

		private static string Pick(Spot s, string key, string plain)
		{
			List<string> cands = Cands(key, plain);
			foreach (string c in cands)
			{
				List<string> l;
				if (s.clips.TryGetValue(c, out l) && l.Count > 0)
				{
					string f = l[s_rng.Next(l.Count)];
					if (l.Count > 1 && f == s_last) f = l[(l.IndexOf(f) + 1) % l.Count];
					s_last = f;
					return f;
				}
			}
			return null;
		}

		private static FMOD.ChannelGroup Group()
		{
			FMOD.Studio.System sys = FMODUnity.RuntimeManager.StudioSystem;
			if (!s_busOk)
			{
				try
				{
					UnityEngine.Object a = UnityEngine.Object.FindObjectOfType(typeof(MGIAudio));
					Array mixers = (Array)AccessTools.Field(typeof(MGIAudio), "Mixers").GetValue(a);
					object mi = mixers.GetValue((int)Mixer.SPOTTER);
					string path = (string)mi.GetType().GetField("FMOD_Bus").GetValue(mi);
					if (sys.getBus(path, out s_bus) == FMOD.RESULT.OK)
					{
						s_bus.lockChannelGroup();
						sys.flushCommands();
						s_busOk = true;
						Log("playing on Heat 5's spotter bus " + path);
					}
				}
				catch (Exception ex)
				{
					Log("spotter bus not found (" + ex.Message + ")");
				}
			}
			FMOD.ChannelGroup cg;
			if (s_busOk && s_bus.getChannelGroup(out cg) == FMOD.RESULT.OK) return cg;
			FMODUnity.RuntimeManager.LowlevelSystem.getMasterChannelGroup(out cg);
			return cg;
		}

		private static void PlayFile(string file)
		{
			StopSound();
			FMOD.Sound snd;
			if (!s_sounds.TryGetValue(file, out snd))
			{
				FMOD.RESULT r = FMODUnity.RuntimeManager.LowlevelSystem.createSound(file, FMOD.MODE.CREATESAMPLE | FMOD.MODE._2D | FMOD.MODE.LOOP_OFF | FMOD.MODE.ACCURATETIME, out snd);
				if (r != FMOD.RESULT.OK)
				{
					Log("cannot load " + file + ": " + r);
					return;
				}
				s_sounds[file] = snd;
			}
			s_hasCh = FMODUnity.RuntimeManager.LowlevelSystem.playSound(snd, Group(), false, out s_ch) == FMOD.RESULT.OK;
		}

		public static void StopSound()
		{
			if (s_hasCh)
			{
				s_ch.stop();
				s_hasCh = false;
			}
		}

		private static void AfterPause(bool is_paused)
		{
			if (s_hasCh) s_ch.setPaused(is_paused);
		}
	}
}
