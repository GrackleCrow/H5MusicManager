// H5 Audio 1.1 (2026-12-19):
// the "now playing" popup (MusicPlayerNotification) shows the album cover instead of the music note for the player's own songs.
// Covers: <game>\H5TrackLoader\music\covers\<song file>.png (or .jpg), written by the Heat 5 Music Manager from the song's own tags
// or a cover / folder picture next to it. Songs are matched by artist + title (music\music.txt). Heat 5's own songs keep the note.
// 1.2 (2026-12-21): the cover fills the popup's height; see Resize.
// Works whichever part plays the songs (this plugin or a track loader with ExtraMusic built in): it only changes the popup's picture.
using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace H5Audio
{
	public static class Covers
	{
		private static string s_dir;
		private static Dictionary<string, string> s_files;                 // artist \n title (lower case) -> cover file
		private static readonly Dictionary<string, Sprite> s_sprites = new Dictionary<string, Sprite>();
		private static readonly Dictionary<int, Image> s_icon = new Dictionary<int, Image>();
		private static readonly Dictionary<int, Sprite> s_note = new Dictionary<int, Sprite>();
		private static readonly Dictionary<int, bool> s_aspect = new Dictionary<int, bool>();
		private static readonly Dictionary<int, Color> s_color = new Dictionary<int, Color>();
		private static readonly Dictionary<int, Image.Type> s_type = new Dictionary<int, Image.Type>();
		private static System.Reflection.FieldInfo s_fTrack, s_fArtist, s_fWidget;
		private static bool s_logged, s_bigLogged;

		public static void Install(Harmony h, string dir)
		{
			s_dir = Path.Combine(dir, "music");
			Type t = AccessTools.TypeByName("MusicPlayerNotification");
			System.Reflection.MethodInfo m = t == null ? null : AccessTools.Method(t, "cb_song_started_event");
			s_fTrack = t == null ? null : AccessTools.Field(t, "m_track_name");
			s_fArtist = t == null ? null : AccessTools.Field(t, "m_artist_name");
			s_fWidget = t == null ? null : AccessTools.Field(t, "m_widget");
			if (m == null || s_fTrack == null || s_fArtist == null || s_fWidget == null)
			{
				Entrypoint.Log("album covers: off (the game's song popup was not found)");
				return;
			}
			h.Patch(m, null, new HarmonyMethod(typeof(Covers), "AfterSongStarted"));
			Entrypoint.Log("album covers: on (" + Map().Count + " songs have a cover in music\\covers)");
		}

		private static string Key(string artist, string title)
		{
			return (artist ?? "").Trim().ToLowerInvariant() + "\n" + (title ?? "").Trim().ToLowerInvariant();
		}

		// music.txt: on|file|artist|title|album|use  ->  covers\<file>.png / .jpg
		private static Dictionary<string, string> Map()
		{
			if (s_files != null) return s_files;
			s_files = new Dictionary<string, string>();
			try
			{
				string txt = Path.Combine(s_dir, "music.txt"), cov = Path.Combine(s_dir, "covers");
				if (File.Exists(txt) && Directory.Exists(cov))
				foreach (string raw in File.ReadAllLines(txt))
				{
					if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
					string[] f = raw.Split('|');
					if (f.Length < 4 || f[0].Trim() != "1") continue;
					foreach (string ext in new[] { ".png", ".jpg", ".jpeg" })
					{
						string p = Path.Combine(cov, f[1].Trim() + ext);
						if (File.Exists(p)) { s_files[Key(f[2], f[3])] = p; break; }
					}
				}
			}
			catch (Exception e)
			{
				Entrypoint.Log("album covers: music.txt not read: " + e.Message);
			}
			// Heat 5's own songs (1.1, downloaded by the Music Manager): covers\heat5\<artist> - <title>.png, the list in heat5_songs.txt (artist|title)
			try
			{
				string txt = Path.Combine(s_dir, "heat5_songs.txt"), cov = Path.Combine(Path.Combine(s_dir, "covers"), "heat5");
				if (File.Exists(txt) && Directory.Exists(cov))
				{
					foreach (string raw in File.ReadAllLines(txt))
					{
						if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
						string[] f = raw.Split('|');
						if (f.Length < 2) continue;
						string k = Key(f[0], f[1]);
						if (s_files.ContainsKey(k)) continue;
						foreach (string ext in new[] { ".png", ".jpg", ".jpeg" })
						{
							string p = Path.Combine(cov, Safe(f[0]) + " - " + Safe(f[1]) + ext);
							if (File.Exists(p)) { s_files[k] = p; break; }
						}
					}
				}
			}
			catch (Exception e)
			{
				Entrypoint.Log("album covers: heat5_songs.txt not read: " + e.Message);
			}
			// NASCAR Heat Ultra's songs from the older Heat games: covers\ultra\<file>.png, the list in ultra\music\music.txt (file|artist|title|...)
			try
			{
				string txt = Path.Combine(Path.Combine(Path.Combine(Path.GetDirectoryName(s_dir), "ultra"), "music"), "music.txt");
				string cov = Path.Combine(Path.Combine(s_dir, "covers"), "ultra");
				if (File.Exists(txt) && Directory.Exists(cov))
				{
					foreach (string raw in File.ReadAllLines(txt))
					{
						if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
						string[] f = raw.Split('|');
						if (f.Length < 3) continue;
						string k = Key(f[1], f[2]);
						if (s_files.ContainsKey(k)) continue;
						foreach (string ext in new[] { ".png", ".jpg", ".jpeg" })
						{
							string p = Path.Combine(cov, Safe(f[0]) + ext);
							if (File.Exists(p)) { s_files[k] = p; break; }
						}
					}
				}
			}
			catch (Exception e)
			{
				Entrypoint.Log("album covers: ultra music.txt not read: " + e.Message);
			}
			return s_files;
		}

		// the Music Manager's Covers.Safe: \ / : * ? " < > | and control characters -> _
		private static string Safe(string s)
		{
			var sb = new System.Text.StringBuilder();
			foreach (char c in (s ?? "").Trim()) sb.Append(c < 32 || "\\/:*?\"<>|".IndexOf(c) >= 0 ? '_' : c);
			return sb.ToString();
		}

		private static Sprite Load(string path)
		{
			Sprite sp;
			if (s_sprites.TryGetValue(path, out sp)) return sp;
			sp = null;
			try
			{
				// with mipmaps + trilinear: the cover is drawn smaller than the file, and without them Unity skips pixels (jagged, "low quality")
				Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
				if (ImageConversion.LoadImage(tex, File.ReadAllBytes(path)) && tex.width > 8 && tex.height > 8)
				{
					tex.wrapMode = TextureWrapMode.Clamp;
					tex.filterMode = FilterMode.Trilinear;
					tex.anisoLevel = 4;
					tex.mipMapBias = -0.3f;      // a touch sharper than plain trilinear
					tex.Apply(true, true);      // build the mipmaps, then free the CPU copy
					UnityEngine.Object.DontDestroyOnLoad(tex);
					sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
					UnityEngine.Object.DontDestroyOnLoad(sp);
				}
				else
				{
					UnityEngine.Object.Destroy(tex);
					Entrypoint.Log("album covers: " + Path.GetFileName(path) + " is not a picture Unity can read");
				}
			}
			catch (Exception e)
			{
				Entrypoint.Log("album covers: " + Path.GetFileName(path) + " not loaded: " + e.Message);
			}
			s_sprites[path] = sp;
			return sp;
		}

		// the music note: the popup's small square picture (by its sprite name when that says so). Logged once, to check in h5audio.log.
		private static Image Icon(object popup)
		{
			int id = ((UnityEngine.Object)popup).GetInstanceID();
			Image found;
			if (s_icon.TryGetValue(id, out found)) return found;
			found = null;
			GameObject w = s_fWidget.GetValue(popup) as GameObject;
			Image[] imgs = w == null ? new Image[0] : w.GetComponentsInChildren<Image>(true);
			float biggest = 0f;
			foreach (Image i in imgs)
			{
				Rect r = i.rectTransform.rect;
				biggest = Math.Max(biggest, Math.Abs(r.width * r.height));
			}
			Image bySquare = null, bySprite = null, byName = null;
			float best = float.MaxValue;
			var log = new List<string>();
			foreach (Image i in imgs)
			{
				Rect r = i.rectTransform.rect;
				string sn = i.sprite == null ? "" : i.sprite.name;
				log.Add(i.name + " [" + sn + "] " + Mathf.RoundToInt(r.width) + "x" + Mathf.RoundToInt(r.height));
				// 2026-12-19 in game: MusicPlayerNotification [RectColor_Black] (the background, on the widget itself), MusicSymbol [MusicPlayer_Icon]
				// (the note), OversizedImage [Feathered_Outline_large]: the sprite's name first, then the object's; never the widget's own picture
				bool root = i.gameObject == w;
				string sl = sn.ToLowerInvariant(), nl = i.name.ToLowerInvariant();
				if (!root && bySprite == null && i.sprite != null && (sl.Contains("icon") || sl.Contains("note") || sl.Contains("symbol"))) bySprite = i;
				if (!root && byName == null && i.sprite != null && (nl.Contains("symbol") || nl.Contains("note") || nl.Contains("icon"))) byName = i;
				float a = Math.Abs(r.width * r.height);
				bool square = r.width > 8f && r.height > 8f && Math.Max(r.width, r.height) <= 1.3f * Math.Min(r.width, r.height);
				if (!root && square && i.sprite != null && a < best && a * 4f <= biggest) { best = a; bySquare = i; }
			}
			found = bySprite ?? byName ?? bySquare;
			if (!s_logged)
			{
				s_logged = true;
				int raw = w == null ? 0 : w.GetComponentsInChildren<RawImage>(true).Length;
				Entrypoint.Log("album covers: song popup pictures: " + (log.Count == 0 ? "none" : string.Join("; ", log.ToArray())) + (raw > 0 ? " (+" + raw + " RawImage)" : "") +
					" -> " + (found == null ? "no music note found (tried again on the next song)" : "music note = " + found.name));
			}
			if (found == null) return null;      // not cached: the popup may not be built yet
			s_icon[id] = found;
			s_note[id] = found.sprite;
			s_aspect[id] = found.preserveAspect;
			s_color[id] = found.color;
			s_type[id] = found.type;
			return found;
		}

		// 1.2 (2026-12-21): the cover fills the popup's whole visible height, flush with its left and bottom edge, and the title
		// and artist move right to fit. The popup is laid out by Unity's layout groups (read from the game's level7):
		//   MusicPlayerNotification  105 high, slides down to y = +10, so 95 of it are on screen; padding left 20, right 30, bottom 10; its width follows
		//     TrackInfoBox           50 high at the bottom; row with 15 between the note and the texts, both centred up and down
		//       MusicSymbol          45 x 45 (LayoutElement)
		//       TextLayoutGroup      title over artist
		// Only these sizes change, so long titles still widen the box. A song without a cover gets the game's own layout back.
		private const float OFF_SCREEN = 10f;

		private sealed class Layout
		{
			public LayoutElement cover;
			public LayoutGroup box;
			public RectTransform row, root;
			public float minW, minH, prefW, prefH, rowH, big;
			public int left, bottom;
		}

		private static readonly Dictionary<int, Layout> s_layout = new Dictionary<int, Layout>();

		private static Layout FindLayout(int id, object popup, Image icon)
		{
			Layout l;
			if (s_layout.TryGetValue(id, out l)) return l;
			GameObject w = s_fWidget.GetValue(popup) as GameObject;
			if (w == null) return null;
			l = new Layout();
			l.cover = icon.GetComponent<LayoutElement>();
			l.row = icon.transform.parent as RectTransform;
			l.box = l.row == null || l.row.parent == null ? null : l.row.parent.GetComponent<LayoutGroup>();
			l.root = l.box == null ? null : l.box.transform as RectTransform;
			if (l.cover == null || l.root == null || l.row.GetComponent<LayoutGroup>() == null || !l.root.IsChildOf(w.transform))
			{
				Entrypoint.Log("album covers: the popup is laid out differently here - covers stay as small as the note");
				l = null;
			}
			else
			{
				l.big = l.root.rect.height - OFF_SCREEN;
				if (l.big < 50f) return null;      // not laid out yet: tried again with the next song
				l.minW = l.cover.minWidth; l.minH = l.cover.minHeight; l.prefW = l.cover.preferredWidth; l.prefH = l.cover.preferredHeight;
				l.rowH = l.row.sizeDelta.y; l.left = l.box.padding.left; l.bottom = l.box.padding.bottom;
			}
			s_layout[id] = l;
			return l;
		}

		private static void Resize(int id, object popup, Image icon, bool big)
		{
			Layout l = FindLayout(id, popup, icon);
			if (l == null) return;
			float h = l.big;
			l.cover.minWidth = big ? h : l.minW;
			l.cover.minHeight = big ? h : l.minH;
			l.cover.preferredWidth = big ? h : l.prefW;
			l.cover.preferredHeight = big ? h : l.prefH;
			l.row.sizeDelta = new Vector2(l.row.sizeDelta.x, big ? h : l.rowH);
			l.box.padding = new RectOffset(big ? 0 : l.left, l.box.padding.right, l.box.padding.top, big ? 0 : l.bottom);
			LayoutRebuilder.MarkLayoutForRebuild(l.root);
			if (big && !s_bigLogged)
			{
				s_bigLogged = true;
				Entrypoint.Log("album covers: large cover " + Mathf.RoundToInt(h) + " x " + Mathf.RoundToInt(h) + " (the note: " + l.prefW + " x " + l.prefH + ")");
			}
		}

		private static void AfterSongStarted(object __instance)
		{
			try
			{
				if (Map().Count == 0) return;
				var track = s_fTrack.GetValue(__instance) as TMPro.TMP_Text;
				var artist = s_fArtist.GetValue(__instance) as TMPro.TMP_Text;
				if (track == null || artist == null) return;
				Image icon = Icon(__instance);
				if (icon == null) return;
				int id = ((UnityEngine.Object)__instance).GetInstanceID();
				string file;
				Sprite cover = Map().TryGetValue(Key(artist.text, track.text), out file) ? Load(file) : null;
				if (cover != null)
				{
					icon.sprite = cover;
					icon.preserveAspect = true;
					icon.type = Image.Type.Simple;
					icon.color = new Color(1f, 1f, 1f, icon.color.a);     // the note may be tinted: the cover in its own colours (the fade's alpha kept)
				}
				else
				{
					icon.sprite = s_note[id];
					icon.preserveAspect = s_aspect[id];
					icon.type = s_type[id];
					icon.color = new Color(s_color[id].r, s_color[id].g, s_color[id].b, icon.color.a);
				}
				Resize(id, __instance, icon, cover != null);
			}
			catch (Exception e)
			{
				Entrypoint.Log("album covers: " + e.Message);
			}
		}
	}
}
