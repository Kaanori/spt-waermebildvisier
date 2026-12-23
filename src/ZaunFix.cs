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
//  WHAT WE DO: only while a thermal camera renders (goggles OR
//  sight camera: ThermalVision.OnPreCull ... OnPostRender) the
//  affected materials get the cutout shader, immediately afterwards the
//  original shader back. Meanwhile _Temperature2 is copied to _Temperature
//  so the fence stays equally "warm".
//
//  Robust: material list rebuilt on every scene change, null-safe, no
//  allocations per frame, several cameras are counted (list of active
//  cameras), restore also on exceptions and on scene change.
// ---------------------------------------------------------------
using SPTushonka.Reflection.Patching;
using System.Reflection;
using System;
using System.Collections.Generic;
using HarmonyLib;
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
		// Cameras currently rendering a thermal image (small, no allocation after startup)
		private static readonly List<ThermalVision> _aktiv = new List<ThermalVision>(4);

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
				_aktiv.Clear();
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

		internal static void KameraAn(ThermalVision kamera)
		{
			try
			{
				if (kamera == null || !kamera.On || !WaermebildVisierPlugin.ZaunReparieren.Value) return;
				if (!_aktiv.Contains(kamera)) _aktiv.Add(kamera);
				if (!_getauscht) Tauschen();
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		internal static void KameraAus(ThermalVision kamera)
		{
			try
			{
				_aktiv.Remove(kamera);
				if (_aktiv.Count == 0) Alles();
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

	// ThermalVision sits on every camera with thermal (goggles = main camera,
	// sight camera). OnPreCull/OnPostRender run per camera and frame.
	internal class ZaunVorPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.OnPreCull));
		}

		[PatchPostfix]
		private static void VorDemRendern(ThermalVision __instance)
		{
			ZaunFix.KameraAn(__instance);
		}
	}

	internal class ZaunNachPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.OnPostRender));
		}

		[PatchPostfix]
		private static void NachDemRendern(ThermalVision __instance)
		{
			ZaunFix.KameraAus(__instance);
		}
	}

	internal class ZaunAusPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.OnDisable));
		}

		[PatchPostfix]
		private static void Aus(ThermalVision __instance)
		{
			ZaunFix.KameraAus(__instance);
		}
	}
}
