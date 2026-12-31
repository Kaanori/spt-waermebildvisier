// ---------------------------------------------------------------
//  ZaunFix - chain-link fence stays see-through in the thermal image
//
//  CAUSE (finding 12.11.2026, shader disassembly):
//  The game shader "p0/Reflective/Bumped Specular SMap Transparent
//  Cutoff" (construction fence fence_ema_01_blue/_white, Cardinal fence, many
//  LOD3 models) computes  farbe = float4(temp, 1)  in the thermal branch
//  (alpha fixed at 1) and only does the alpha test (clip against _Cutoff)
//  AFTERWARDS. No pixel is ever discarded - the fence becomes a solid surface.
//  "p0/Cutout/Bumped Diffuse" tests BEFORE the thermal branch.
//
//  WHAT WE DO: while any thermal camera is on (goggles OR sight camera,
//  see Steuerung in WaermebildVisier.cs) the affected materials get the
//  cutout shader, afterwards the original shader back. Meanwhile
//  _Temperature2 is copied to _Temperature so the fence stays equally "warm".
//
//  5.0: the old per-camera hooks (ThermalVision.OnPreCull/OnPostRender)
//  no longer run, the old component is dead. So the swap now lasts as
//  long as thermal is on, not just for one camera's render. Side effect:
//  with ONLY a thermal sight on (no goggles) these fences use the cutout
//  shader in the normal view around the scope too.
//
//  Robust: material list rebuilt on every scene change, null-safe, no
//  allocations per frame, restore also on exceptions and on scene change.
// ---------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WaermebildVisier
{
	internal static class ZaunFix
	{
		private const string FehlerShader = "p0/Reflective/Bumped Specular SMap Transparent Cutoff";
		private const string ErsatzShader = "p0/Cutout/Bumped Diffuse";

		private static readonly int TempId = Shader.PropertyToID("_Temperature");
		private static readonly int Temp2Id = Shader.PropertyToID("_Temperature2");

		private struct Eintrag
		{
			public Material Mat;
			public Shader Original;
			public Vector4 Temp;
			public bool HatTemp;
			public bool HatTemp2;
		}

		private static bool _veraltet = true;
		private static bool _getauscht;
		private static bool _fehlerGemeldet;
		private static Shader _ersatz;
		private static readonly List<Eintrag> _liste = new List<Eintrag>();

		internal static void Starten()
		{
			SceneManager.add_sceneLoaded(new Action<Scene, LoadSceneMode>((s, m) => NeuerSzene()));
		}

		private static void NeuerSzene()
		{
			try
			{
				// Restore first, while the list is still valid (materials from bundles survive scenes)
				Alles();
			}
			finally
			{
				_veraltet = true;
			}
		}

		// Search all affected materials once per scene - never per frame.
		private static void Sammeln()
		{
			_veraltet = false;
			_liste.Clear();
			Material[] alle = Resources.FindObjectsOfTypeAll<Material>();
			for (int i = 0; i < alle.Length; i++)
			{
				Material m = alle[i];
				if (m == null) continue;
				Shader s = m.shader;
				if (s == null) continue;
				string name = s.name;
				if (_ersatz == null && name == ErsatzShader) _ersatz = s;
				if (name != FehlerShader) continue;
				_liste.Add(new Eintrag
				{
					Mat = m,
					Original = s,
					HatTemp = m.HasProperty(TempId),
					HatTemp2 = m.HasProperty(Temp2Id)
				});
			}
			if (_ersatz == null) _ersatz = Shader.Find(ErsatzShader);
			WaermebildVisierPlugin.Log.LogInfo(_liste.Count + " materials with a broken alpha test found in thermal view, replacement shader "
				+ (_ersatz != null ? "da" : "MISSING"));
		}

		/// <summary>Called every frame with "is any thermal camera on". Cheap when nothing changes.</summary>
		internal static void Setzen(bool waermebildAn)
		{
			try
			{
				bool soll = waermebildAn && WaermebildVisierPlugin.ZaunReparieren.Value;
				if (soll)
				{
					if (!_getauscht) Tauschen();
				}
				else if (_getauscht)
				{
					Alles();
				}
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		private static void Tauschen()
		{
			if (_veraltet) Sammeln();
			if (_ersatz == null || _liste.Count == 0) return;
			// Set beforehand: on an exception mid-run, Zurueck restores everything.
			_getauscht = true;
			for (int i = 0; i < _liste.Count; i++)
			{
				Eintrag e = _liste[i];
				if (e.Mat == null) continue;
				// Read values BEFORE the swap (current state, not the one from collecting)
				if (e.HatTemp) e.Temp = e.Mat.GetVector(TempId);
				Vector4 t2 = e.HatTemp2 ? e.Mat.GetVector(Temp2Id) : e.Temp;
				_liste[i] = e;
				e.Mat.shader = _ersatz;
				e.Mat.SetVector(TempId, t2);
			}
		}

		// Everything back to the original state - each entry guarded individually.
		private static void Alles()
		{
			if (!_getauscht) return;
			_getauscht = false;
			for (int i = 0; i < _liste.Count; i++)
			{
				try
				{
					Eintrag e = _liste[i];
					if (e.Mat == null) continue;
					e.Mat.shader = e.Original;
					if (e.HatTemp) e.Mat.SetVector(TempId, e.Temp);
				}
				catch (Exception fehler)
				{
					Melden(fehler);
				}
			}
		}

		private static void Melden(Exception fehler)
		{
			if (_fehlerGemeldet) return;
			_fehlerGemeldet = true;
			WaermebildVisierPlugin.Log.LogError("FenceFix: " + fehler);
		}
	}
}
