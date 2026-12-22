// H5 Core plugin start (2026-12-15). Copy to a plugin's src/ as Entry.cs; replace H5Audio (the namespace of Plugin) and h5audio.log (its log name).
// A plugin must not load the game code (Assembly-CSharp) itself: H5 Core runs before Unity has registered its internal calls, and if the
// game code loads there, the track loader hooks too early and basic Unity calls stay broken: the game does not start (tester, Paint Booth
// Plus V1.0). Two things load it: H5 Core inspecting every class of the plugin (only when it finds no Doorstop.Entrypoint.Start), and
// entering Plugin.Start, whose class uses game types. So H5 Core finds this class, and Plugin.Start waits until Unity has loaded the
// game code. Keep this class free of game, Unity and Harmony types. Test: plugins/mono_test before every release.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Doorstop
{
	public static class Entrypoint
	{
		private static int s_go;

		public static void Start()
		{
			AppDomain.CurrentDomain.AssemblyLoad += OnLoad;
			foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) Check(a);
		}

		private static void OnLoad(object sender, AssemblyLoadEventArgs e) { Check(e.LoadedAssembly); }

		private static void Check(Assembly a)
		{
			if (a.GetName().Name != "Assembly-CSharp" || Interlocked.Exchange(ref s_go, 1) == 1) return;
			AppDomain.CurrentDomain.AssemblyLoad -= OnLoad;
			// caught here, not in Go: a type that cannot load fails before Go's own code runs, and must not stop the game's load
			try { Go(); }
			catch (Exception ex)
			{
				try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(typeof(Entrypoint).Assembly.Location), "../h5audio.log"), "start failed: " + ex + Environment.NewLine); } catch { }
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void Go() { H5Audio.Plugin.Start(); }
	}
}
