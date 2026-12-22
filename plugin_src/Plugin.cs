// H5 Audio 1.0 (2026-12-14, follows the H5 Core modder's guide): the Heat 5 Music Manager's and Spotter Manager's
// music and spotters (the H5 Track Loader's ExtraMusic and CustomSpotters modules) as an H5 Core plugin: <game>\H5TrackLoader\plugins\H5Audio.dll.
// It replaces the H5 Audio Loader add-on, which set up Doorstop itself (winhttp.dll, doorstop_config.ini) - the H5 Core guide leaves that to H5 Core.
// Songs: <game>\H5TrackLoader\music, spotters: <game>\H5TrackLoader\spotters - the same folders the track loader's own modules read.
// A track loader that has music / spotters built in runs them itself: that part of this plugin then stays off (two copies would play twice).
// Log: <game>\H5TrackLoader\h5audio.log (and loader.log, output_log.txt).
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;

[assembly: AssemblyTitle("H5 Audio")]
[assembly: AssemblyProduct("H5 Audio (Heat 5 Music Manager / Spotter Manager)")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace H5Audio
{
	internal static class PluginInfo
	{
		public const string LogName = "h5audio.log";
		public const string Short = "H5 Audio plugin";
	}

	public static class Plugin
	{
		private static int s_started, s_hooked;
		private static bool s_music = true, s_spotters = true, s_covers = true;

		public static void Start()
		{
			if (Interlocked.Exchange(ref s_started, 1) == 1) return;
			try
			{
				File.WriteAllText(Entrypoint.LogPath(), "");
				Entrypoint.Log("H5 Audio 1.2 started in " + Entrypoint.Dir() + "; track loader " + (Loader.Asm == null ? "none found" : Loader.Asm.GetName().Name + " " + Loader.Version()));
				foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
					if (a.GetName().Name == "H5AudioLoader") { Entrypoint.Log("staying off: the old H5 Audio Loader add-on is running in this game"); return; }
				if (Loader.T("H5TrackLoader.ExtraMusic") != null) { s_music = false; Entrypoint.Log("music: the running track loader plays it itself (H5TrackLoader\\music)"); }
				if (Loader.T("H5TrackLoader.CustomSpotters") != null) { s_spotters = false; Entrypoint.Log("spotters: the running track loader plays them itself (H5TrackLoader\\spotters)"); }
				AppDomain.CurrentDomain.AssemblyLoad += (s, e) => Check(e.LoadedAssembly);
				foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) Check(a);
			}
			catch (Exception ex)
			{
				Entrypoint.Log("start failed: " + ex);
			}
		}

		private static void Check(Assembly a)
		{
			if (a.GetName().Name != "Assembly-CSharp" || Interlocked.Exchange(ref s_hooked, 1) == 1) return;
			Harmony h = new Harmony("h5.audio");
			if (s_music) try { GoMusic(h); } catch (Exception ex) { Entrypoint.Log("music not hooked: " + ex); }
			if (s_spotters) try { GoSpotters(h); } catch (Exception ex) { Entrypoint.Log("spotters not hooked: " + ex); }
			// album covers in the song popup (1.1): also when a track loader plays the songs itself
			if (s_covers) try { GoCovers(h); } catch (Exception ex) { Entrypoint.Log("album covers not hooked: " + ex); }
		}

		// compiled only once Assembly-CSharp is loaded (a direct call made Mono load the module types too early)
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void GoMusic(Harmony h) { ExtraMusic.Install(h, Entrypoint.Dir()); }

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void GoCovers(Harmony h) { Covers.Install(h, Entrypoint.Dir()); }

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void GoSpotters(Harmony h) { CustomSpotters.Install(h, Entrypoint.Dir()); }
	}
}
