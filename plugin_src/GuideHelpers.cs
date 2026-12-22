// H5 Core modder's guide (2026-12-14): plugins can start before the game's System.Core is reachable, and a System.Core type (HashSet<>, Func<>) in a
// class's fields makes the whole class fail to load. This is a small mscorlib-only set used in their place.
using System.Collections;
using System.Collections.Generic;

internal sealed class Set<T> : IEnumerable<T>
{
	private readonly Dictionary<T, bool> m_d;
	public Set() { m_d = new Dictionary<T, bool>(); }
	public Set(IEqualityComparer<T> cmp) { m_d = new Dictionary<T, bool>(cmp); }
	public Set(IEnumerable<T> items) : this() { foreach (T x in items) Add(x); }
	public Set(IEnumerable<T> items, IEqualityComparer<T> cmp) : this(cmp) { foreach (T x in items) Add(x); }
	public bool Add(T x) { if (m_d.ContainsKey(x)) return false; m_d[x] = true; return true; }
	public bool Contains(T x) { return m_d.ContainsKey(x); }
	public bool Remove(T x) { return m_d.Remove(x); }
	public void Clear() { m_d.Clear(); }
	public int Count { get { return m_d.Count; } }
	public void UnionWith(IEnumerable<T> items) { foreach (T x in items) Add(x); }
	public IEnumerator<T> GetEnumerator() { return m_d.Keys.GetEnumerator(); }
	IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
}

// H5 Core modder's guide: plugin messages also go to the game's output_log.txt via UnityEngine.Debug.Log (found by reflection), plugin name in front
internal static class UnityLog
{
	private static System.Reflection.MethodInfo s_log;
	private static bool s_looked;
	public static void Write(string line)
	{
		try
		{
			if (!s_looked || s_log == null)
			{
				s_looked = true;
				foreach (System.Reflection.Assembly a in System.AppDomain.CurrentDomain.GetAssemblies())
				{
					System.Type t = a.GetType("UnityEngine.Debug", false);
					if (t == null) continue;
					s_log = t.GetMethod("Log", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new System.Type[] { typeof(object) }, null);
					if (s_log != null) break;
				}
			}
			if (s_log != null) s_log.Invoke(null, new object[] { line });
		}
		catch { }
	}
}
