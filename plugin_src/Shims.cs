// Shared stand-ins for the H5 Track Loader parts these plugins' code used when it lived inside the loader (2026-12-13:
// moving Bristol Dirt Cup / track ambience / career slot into plugins so the track packages need no loader of their own). Everything is
// found at run time in whichever loader is running (the Dec 5 loader, the weather loader and ours all have Tracks.Slots / Slot.dir+kv,
// ModSwitch.On, N22Leagues.RealFuture, Doorstop.Entrypoint.Log); nothing links to a loader build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using MGI;

namespace H5Audio
{
	internal static class Loader
	{
		private static Assembly s_asm;

		// the running H5 Track Loader (H5TrackLoader.Main under H5 Core, else H5TrackLoader)
		public static Assembly Asm
		{
			get
			{
				if (s_asm != null) return s_asm;
				foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
				{
					string n = a.GetName().Name;
					if ((n == "H5TrackLoader.Main" || n == "H5TrackLoader") && a.GetType("H5TrackLoader.Tracks", false) != null) { s_asm = a; break; }
				}
				return s_asm;
			}
		}

		public static Type T(string name) { return Asm == null ? null : Asm.GetType(name, false); }

		public static string Version()
		{
			try { return System.Diagnostics.FileVersionInfo.GetVersionInfo(Asm.Location).FileVersion; } catch (Exception) { return "?"; }
		}
	}

	internal static class Entrypoint
	{
		private static string s_dir;
		private static MethodInfo s_loaderLog;
		private static bool s_looked;

		// <game>\H5TrackLoader (the plugin sits in H5TrackLoader\plugins\ or a sub-folder of it)
		public static string Dir()
		{
			if (s_dir != null) return s_dir;
			string d = null;
			try { d = Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location); } catch (Exception) { }
			for (string x = d; !string.IsNullOrEmpty(x); x = Path.GetDirectoryName(x))
				if (string.Equals(Path.GetFileName(x), "H5TrackLoader", StringComparison.OrdinalIgnoreCase)) { s_dir = x; return x; }
			s_dir = Path.Combine(Environment.CurrentDirectory, "H5TrackLoader");
			return s_dir;
		}

		public static string LogPath() { return Path.Combine(Dir(), PluginInfo.LogName); }

		// own log, and the running loader's loader.log too
		public static void Log(string line)
		{
			try { File.AppendAllText(LogPath(), DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine); } catch { }
			try
			{
				if (!s_looked)
				{
					s_looked = true;
					Type t = Loader.T("Doorstop.Entrypoint");
					s_loaderLog = t == null ? null : t.GetMethod("Log", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
				}
				if (s_loaderLog != null) s_loaderLog.Invoke(null, new object[] { "[" + PluginInfo.Short + "] " + line });
			}
			catch { }
			UnityLog.Write("[" + PluginInfo.Short + "] " + line);
		}
	}

	internal static class ModSwitch
	{
		public static bool On(string name)
		{
			try
			{
				Type t = Loader.T("H5TrackLoader.ModSwitch");
				MethodInfo m = t == null ? null : t.GetMethod("On", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
				if (m != null) return (bool)m.Invoke(null, new object[] { name });
			}
			catch (Exception) { }
			return true;
		}
	}

	internal static class ModPresence
	{
		public static bool Ultra(string loaderDir)
		{
			return File.Exists(Path.Combine(Path.Combine(loaderDir, "ultra"), "ultra_settings.txt"));
		}
	}

	internal static class GameCompat
	{
		private static readonly MethodInfo s_future = AccessTools.Method(typeof(GameYearManager), "IsFutureYearActive");

		// true on the 2021 build (no 2022 season in the game code)
		public static bool Is2021Build { get { return s_future == null; } }

		// GameYearManager.IsFutureYearActive (the 2022 season picked); always false on the 2021 build
		public static bool FutureYear()
		{
			if (s_future == null) return false;
			try { return (bool)s_future.Invoke(MGI.Types.LazySingleton<GameYearManager>.Instance, null); } catch (Exception) { return false; }
		}
	}

	internal static class N22Leagues
	{
		private static MethodInfo s_m;
		private static bool s_looked;

		// the loader's own answer (it can fake the 2022 season while its series hooks run); the game's when there is none
		public static bool RealFuture()
		{
			try
			{
				if (!s_looked)
				{
					s_looked = true;
					Type t = Loader.T("H5TrackLoader.N22Leagues");
					s_m = t == null ? null : t.GetMethod("RealFuture", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
				}
				if (s_m != null) return (bool)s_m.Invoke(null, null);
			}
			catch (Exception) { }
			return GameCompat.FutureYear();
		}
	}

	internal static class Tracks
	{
		public class Slot
		{
			public string dir;
			public Dictionary<string, string> kv = new Dictionary<string, string>();
			public string S(string k, string def = null) { string v; return kv.TryGetValue(k, out v) ? v : def; }
			public string L(string k, string league, string def = null) { return S(k + "." + league) ?? S(k, def); }
		}

		// the running loader's add-on track slots (its slot.txt values); empty without a loader
		public static List<Slot> Slots()
		{
			List<Slot> r = new List<Slot>();
			try
			{
				Type t = Loader.T("H5TrackLoader.Tracks");
				MethodInfo m = t == null ? null : t.GetMethod("Slots", BindingFlags.Public | BindingFlags.Static);
				System.Collections.IEnumerable list = m == null ? null : m.Invoke(null, null) as System.Collections.IEnumerable;
				if (list == null) return r;
				foreach (object o in list)
				{
					FieldInfo fk = o.GetType().GetField("kv"), fd = o.GetType().GetField("dir");
					Dictionary<string, string> kv = fk == null ? null : fk.GetValue(o) as Dictionary<string, string>;
					if (kv != null) r.Add(new Slot { kv = kv, dir = fd == null ? null : fd.GetValue(o) as string });
				}
			}
			catch (Exception ex)
			{
				Entrypoint.Log("track slots not read: " + ex.Message);
			}
			return r;
		}
	}
}
