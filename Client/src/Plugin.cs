// Larger backpacks - client part (grid arrangement)
//
// Backpacks with SEVERAL grids (e.g. Dragon Egg MKII, Mystery Ranch SATL)
// bring their window layout as a ready-made template in the item bundle:
// TemplatedGridsView with fixed-position GridViews (_presetGridViews). On
// showing, each GridView sets its size from the grid size
// (GridView.OnGridResized -> sizeDelta = cells x 63 px), but the POSITIONS
// remain those from the template. If the server part enlarges the grids,
// they therefore grow over each other.
//
// On first showing, this plugin remembers the original arrangement of the
// template and after showing shifts each grid right/down by exactly
// as much as the grids to its left or above it have grown.
// Spacing is preserved. Then the template's frame grows along.
//
// It ONLY acts if at least one grid is actually bigger than in the
// template. Backpacks in original size and backpacks with only one grid
// (GeneratedGridsView) remain untouched. There is no Update() call:
// computation only happens when a backpack is opened.

using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace GroessereRucksaecke.Client
{
	// Soft reference to the old standalone plugin so that it is loaded before us
	// and we reliably detect it (avoid double patching).
	[BepInPlugin(Guid, "GroessereRucksaecke Client", "2.0.0")]
	[BepInDependency(AltGuid, BepInDependency.DependencyFlags.SoftDependency)]
	public class Plugin : BasePlugin
	{
		internal const string Guid = "com.kaan.groessererucksaecke";
		internal const string AltGuid = "com.kaan.rucksackanordnung";

		internal static new ManualLogSource Log;
		internal static ConfigEntry<bool> Aktiv;

		public override void Load()
		{
			Log = base.Log;
			Aktiv = Config.Bind("Backpacks", "Fix overlapping compartments", true,
				"Moves the compartments of multi-compartment backpacks apart when GroessereRucksaecke has enlarged them, so they no longer overlap. Applies the next time a backpack is opened.");

			try
			{
				if (AltesPluginAktiv(out string grund))
				{
					Log.LogInfo("Old standalone plugin RucksackAnordnung is installed (" + grund + ") - staying off to avoid patching twice. Delete RucksackAnordnung.dll to use this one.");
					return;
				}
				new ShowPatch().Enable();
				Log.LogInfo("Compartment layout fix active");
			}
			catch (Exception e)
			{
				Log.LogWarning("Could not start: " + e.Message);
			}
		}

		private static bool AltesPluginAktiv(out string grund)
		{
			grund = null;
			if (IL2CPPChainloader.Instance.Plugins.ContainsKey(AltGuid))
			{
				grund = "plugin " + AltGuid;
				return true;
			}
			MethodBase ziel = ShowPatch.Ziel();
			Patches info = ziel != null ? Harmony.GetPatchInfo(ziel) : null;
			if (info != null && info.Owners.Contains(AltGuid))
			{
				grund = "Harmony patch " + AltGuid;
				return true;
			}
			return false;
		}
	}

	internal class ShowPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return FindTarget();
		}

		private static MethodBase FindTarget() { return Ziel(); }

		internal static MethodBase Ziel()
		{
			return AccessTools.Method(typeof(TemplatedGridsView), nameof(TemplatedGridsView.Show), new[]
			{
				typeof(CompoundItem), typeof(ItemContext), typeof(ItemController),
				typeof(FilterPanel), typeof(ItemUiContext), typeof(bool)
			});
		}

		[PatchPrefix]
		private static void Prefix(TemplatedGridsView __instance)
		{
			if (!Plugin.Aktiv.Value || __instance == null) return;
			try { Anordnung.Merken(__instance); }
			catch (Exception e) { Anordnung.Warnen("Remember", e); }
		}

		[PatchPostfix]
		private static void Postfix(TemplatedGridsView __instance)
		{
			if (!Plugin.Aktiv.Value || __instance == null) return;
			try { Anordnung.Ordnen(__instance); }
			catch (Exception e) { Anordnung.Warnen("Arrange", e); }
		}
	}

	// Attached to the template and records its original arrangement.
	// Coordinates: relative to the top left corner of the template frame,
	// x to the right, y DOWNWARD (in the frame's local units).
	internal sealed class Anordnung : MonoBehaviour
	{
		public Anordnung(IntPtr pointer) : base(pointer) { }

		private const float Toleranz = 2f;

		private static readonly HashSet<string> Gemeldet = new HashSet<string>();

		private RectTransform[] _faecher;
		private Rect[] _original;
		private Vector2 _rahmenOriginal;
		// Label/filter buttons per grid (_gridButtons/_slotButtons of the
		// template). They don't sit in the grid itself but next to it in the frame,
		// and therefore have to move along with their grid.
		private RectTransform[] _knopf;
		private Rect[] _knopfOriginal;
		private bool _ueberspringen;
		private bool _bereit;      // Remembering ran through completely
		private bool _veraendert;  // we have already moved something on this template
		private static bool _warnungGezeigt;

		// Report once per game start, not on every opening of a backpack.
		internal static void Warnen(string wo, Exception e)
		{
			if (_warnungGezeigt) return;
			_warnungGezeigt = true;
			Plugin.Log.LogWarning(wo + ": " + e.Message + " (further messages suppressed)");
		}

		internal static void Merken(TemplatedGridsView view)
		{
			if (view.GetComponent<Anordnung>() != null)
			{
				return;
			}
			Anordnung a = view.gameObject.AddComponent<Anordnung>();
			RectTransform rahmen = (RectTransform)view.transform;

			IEnumerable<Component> grids = (view._presetGridViews ?? Array.Empty<GridView>()).Where(g => g != null).Cast<Component>();
			IEnumerable<Component> slots = (view._presetSlotViews ?? Array.Empty<SlotView>()).Where(s => s != null).Cast<Component>();
			a._faecher = grids.Concat(slots).Select(c => (RectTransform)c.transform).ToArray();

			// With fewer than two grids there is nothing to arrange. If the
			// grids are in a LayoutGroup, Unity arranges them itself.
			a._ueberspringen = a._faecher.Length < 2 || a._faecher.Any(f =>
			{
				LayoutGroup lg = f.parent != null ? f.parent.GetComponent<LayoutGroup>() : null;
				return lg != null && lg.enabled;
			});
			if (a._ueberspringen)
			{
				a._bereit = true;
				return;
			}
			a._original = a._faecher.Select(f => Messen(rahmen, f)).ToArray();
			var knoepfe = new Dictionary<Transform, RectTransform>();
			if (view._gridButtons != null)
			{
				foreach (var kv in view._gridButtons)
				{
					if (kv.Key != null && kv.Value != null) knoepfe[kv.Key.transform] = (RectTransform)kv.Value.transform;
				}
			}
			if (view._slotButtons != null)
			{
				foreach (var kv in view._slotButtons)
				{
					if (kv.Key != null && kv.Value != null) knoepfe[kv.Key.transform] = (RectTransform)kv.Value.transform;
				}
			}
			a._knopf = new RectTransform[a._faecher.Length];
			a._knopfOriginal = new Rect[a._faecher.Length];
			for (int i = 0; i < a._faecher.Length; i++)
			{
				// A button hanging in the grid itself moves along anyway.
				if (knoepfe.TryGetValue(a._faecher[i], out RectTransform k) && !k.IsChildOf(a._faecher[i]))
				{
					a._knopf[i] = k;
					a._knopfOriginal[i] = Messen(rahmen, k);
				}
			}
			a._rahmenOriginal = rahmen.rect.size;
			a._bereit = true;
		}

		internal static void Ordnen(TemplatedGridsView view)
		{
			Anordnung a = view.GetComponent<Anordnung>();
			if (a == null || !a._bereit || a._ueberspringen)
			{
				return;
			}
			a.Anwenden((RectTransform)view.transform, view.gameObject.name);
		}

		private void Anwenden(RectTransform rahmen, string name)
		{
			int n = _faecher.Length;
			Vector2[] groesse = new Vector2[n];
			for (int i = 0; i < n; i++)
			{
				groesse[i] = _faecher[i] != null ? Messen(rahmen, _faecher[i]).size : _original[i].size;
			}

			// Only act if a grid is really bigger than in the template
			// (original size = do nothing). If this template was already changed,
			// the computation continues so that everything gets back into place.
			bool gewachsen = false;
			for (int i = 0; i < n && !gewachsen; i++)
			{
				gewachsen = groesse[i].x - _original[i].width > Toleranz || groesse[i].y - _original[i].height > Toleranz;
			}
			if (!gewachsen && !_veraendert)
			{
				return;
			}

			float[] x = Verteilen(n, i => _original[i].xMin, i => _original[i].xMax, i => groesse[i].x - _original[i].width);
			float[] y = Verteilen(n, i => _original[i].yMin, i => _original[i].yMax, i => groesse[i].y - _original[i].height);

			// Let the frame grow by as much as the grids extend beyond their
			// old outline.
			float altRechts = _original.Max(r => r.xMax);
			float altUnten = _original.Max(r => r.yMax);
			float neuRechts = Enumerable.Range(0, n).Max(i => x[i] + groesse[i].x);
			float neuUnten = Enumerable.Range(0, n).Max(i => y[i] + groesse[i].y);
			Vector2 ziel = _rahmenOriginal + new Vector2(Mathf.Max(0f, neuRechts - altRechts), Mathf.Max(0f, neuUnten - altUnten));
			RahmenSetzen(rahmen, ziel);

			bool verschoben = false;
			for (int i = 0; i < n; i++)
			{
				RectTransform f = _faecher[i];
				if (f == null)
				{
					continue;
				}
				Rect jetzt = Messen(rahmen, f);
				float dx = x[i] - jetzt.xMin;
				float dy = y[i] - jetzt.yMin;
				if (Mathf.Abs(dx) > 0.01f || Mathf.Abs(dy) > 0.01f)
				{
					f.position += rahmen.TransformVector(new Vector3(dx, -dy, 0f));
					verschoben = true;
				}
				// Button by the same shift as the grid, computed from its
				// original position (repeatable, no accumulation).
				RectTransform k = _knopf[i];
				if (k != null)
				{
					Rect kJetzt = Messen(rahmen, k);
					float kx = _knopfOriginal[i].xMin + (x[i] - _original[i].xMin) - kJetzt.xMin;
					float ky = _knopfOriginal[i].yMin + (y[i] - _original[i].yMin) - kJetzt.yMin;
					if (Mathf.Abs(kx) > 0.01f || Mathf.Abs(ky) > 0.01f)
					{
						k.position += rahmen.TransformVector(new Vector3(kx, -ky, 0f));
					}
				}
			}

			_veraendert = gewachsen;
			LayoutRebuilder.MarkLayoutForRebuild(rahmen);

			if (verschoben && Gemeldet.Add(name))
			{
				Plugin.Log.LogInfo($"{name}: {n} compartments rearranged, frame {_rahmenOriginal.x:0}x{_rahmenOriginal.y:0} -> {ziel.x:0}x{ziel.y:0}");
			}
		}

		// Arranges along one axis: each grid moves up by (shift +
		// growth) of the furthest-shifted grid that lies completely
		// before it. What was separate before thus stays separate.
		private static float[] Verteilen(int n, Func<int, float> anfang, Func<int, float> ende, Func<int, float> wachstum)
		{
			int[] reihenfolge = Enumerable.Range(0, n).OrderBy(anfang).ToArray();
			float[] schub = new float[n];
			foreach (int i in reihenfolge)
			{
				float s = 0f;
				foreach (int j in reihenfolge)
				{
					if (j != i && ende(j) <= anfang(i) + Toleranz)
					{
						s = Mathf.Max(s, schub[j] + Mathf.Max(0f, wachstum(j)));
					}
				}
				schub[i] = s;
			}
			return Enumerable.Range(0, n).Select(i => anfang(i) + schub[i]).ToArray();
		}

		private static void RahmenSetzen(RectTransform rahmen, Vector2 ziel)
		{
			Vector2 d = ziel - rahmen.rect.size;
			if (Mathf.Abs(d.x) > 0.01f || Mathf.Abs(d.y) > 0.01f)
			{
				// Top left corner stays put.
				rahmen.sizeDelta += d;
				rahmen.anchoredPosition += new Vector2(d.x * rahmen.pivot.x, -d.y * (1f - rahmen.pivot.y));
			}
			// In case a layout above determines the size, it needs this
			// minimum size, otherwise it shrinks the frame back again.
			LayoutElement le = rahmen.GetComponent<LayoutElement>() ?? rahmen.gameObject.AddComponent<LayoutElement>();
			le.minWidth = ziel.x;
			le.minHeight = ziel.y;
			if (le.preferredWidth >= 0f) le.preferredWidth = Mathf.Max(le.preferredWidth, ziel.x);
			if (le.preferredHeight >= 0f) le.preferredHeight = Mathf.Max(le.preferredHeight, ziel.y);
		}

		// Il2Cpp array: GetWorldCorners writes into it, a managed array would only be copied.
		private static readonly Il2CppStructArray<Vector3> Ecken = new Il2CppStructArray<Vector3>(4);

		// Rectangle of a grid relative to the top left corner of the frame.
		private static Rect Messen(RectTransform rahmen, RectTransform f)
		{
			f.GetWorldCorners(Ecken);
			Vector3 lu = rahmen.InverseTransformPoint(Ecken[0]); // bottom left
			Vector3 ro = rahmen.InverseTransformPoint(Ecken[2]); // top right
			Rect r = rahmen.rect;
			return Rect.MinMaxRect(lu.x - r.xMin, r.yMax - ro.y, ro.x - r.xMin, r.yMax - lu.y);
		}
	}
}
