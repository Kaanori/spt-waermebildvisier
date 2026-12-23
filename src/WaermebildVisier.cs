// ---------------------------------------------------------------
//  WaermebildVisier - the thermal goggles work through the scope too
//
//  WHY YOU OTHERWISE SEE NOTHING: a magnifying sight draws
//  its image with its OWN small camera (OpticComponentUpdater)
//  and puts it on the lens. In the game this camera only gets thermal
//  if the sight ITSELF is a thermal sight - see
//  OpticComponentUpdater.CopyComponentFromOptic. The goggles (T-7), in
//  contrast, sit only on the main camera. On top of that, the lens image
//  isn't even drawn with thermal - LinseUndPunkt.cs
//  lifts that. Only both together give a thermal image in the scope.
//
//  WHAT WE DO HERE: while the goggles are on, we also switch on thermal
//  on the sight camera, with exactly the values of the goggles.
//  We leave thermal sights (FLIR, Echo1) alone, the game handles
//  those itself.
//
//  LateUpdate instead of CopyComponentFromOptic: the latter only runs when
//  the sight changes. But the goggles can be switched on and off
//  in the middle of aiming, so we check every frame.
// ---------------------------------------------------------------
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT.CameraControl;
using HarmonyLib;

namespace WaermebildVisier
{
	[BepInPlugin("com.kaan.waermebildvisier", "WaermebildVisier", "2.0.0")]
	public class WaermebildVisierPlugin : BasePlugin
	{
		internal static new ManualLogSource Log;
		internal static ConfigEntry<bool> Aktiv;
#if SPT41
		internal static ConfigEntry<bool> GlasAusblenden;
#endif
		internal static ConfigEntry<bool> ZaunReparieren;

		public override void Load()
		{
			Log = base.Log;
			Aktiv = Config.Bind("General", "Enabled", true,
				"Use thermal goggles with all sights: the dot of red dot/holo sights and thermal image in the scope.");
#if SPT41
			GlasAusblenden = Config.Bind("General", "Hide glass", true,
				"With thermal on, hide the glass of red dot/holo sights so you can see through.");
#endif
			ZaunReparieren = Config.Bind("General", "Fix see-through fences in thermal (game shader bug)", true,
				"Chain-link fences (e.g. blue construction fence on Factory) turn into solid walls in thermal vision because of a game shader bug. While a thermal camera renders, affected materials get a correct cutout shader.");
			SettingsMigration.Run(Config, Log,
				("Allgemein", "Aktiv", Aktiv),
				("Allgemein", "Fix see-through fences in thermal (game shader bug)", ZaunReparieren));
#if SPT41
			gameObject.AddComponent<GlasAusblender>();
#endif
			new VisierKameraPatch().Enable();
			// 5.0-CHECK: SSAAPropagator no longer has the thermal lock (methods are gone).
			// LinseUndPunkt and GlasAusblender are off until the in-game test shows whether they are still needed.
			new ZaunVorPatch().Enable();
			new ZaunNachPatch().Enable();
			new ZaunAusPatch().Enable();
			ZaunFix.Starten();
			Log.LogInfo("WaermebildVisier loaded");
		}
	}

	internal class VisierKameraPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(OpticComponentUpdater), nameof(OpticComponentUpdater.LateUpdate));
		}

		// Did WE switch on the sight camera's thermal? Only then
		// do we switch it off again - a real thermal sight
		// is none of our business.
		private static bool _vonUnsAn;
		private static bool _fehlerGemeldet;

		[PatchPostfix]
		private static void Nachher(OpticComponentUpdater __instance)
		{
			try
			{
				ThermalVision visier = __instance.thermalVision;
				OpticSight sicht = __instance._opticSight;
				if (visier == null || sicht == null)
				{
					return;
				}

				OpticSettings.ThermalVisionModule eigenes = sicht.OpticSettings != null ? sicht.OpticSettings.ThermalVision : null;
				if (eigenes != null && eigenes.IsEnabled)
				{
					_vonUnsAn = false;
					return;
				}

				ThermalVision brille = CameraManager.Instance?.EffectsController?.ThermalVision?.TryCast<ThermalVision>();
				bool brilleAn = WaermebildVisierPlugin.Aktiv.Value
					&& brille != null && brille.enabled && brille.On;

				if (brilleAn)
				{
					if (!_vonUnsAn || !visier.enabled || !visier.On)
					{
						Uebernehmen(brille, visier);
						visier.enabled = true;
						visier.On = true;
						if (!_vonUnsAn)
						{
							WaermebildVisierPlugin.Log.LogInfo("Goggles on - thermal image in the sight too " + sicht.name);
						}
						_vonUnsAn = true;
					}
				}
				else if (_vonUnsAn)
				{
					visier.On = false;
					visier.enabled = false;
					_vonUnsAn = false;
				}
			}
			catch (Exception fehler)
			{
				if (!_fehlerGemeldet)
				{
					_fehlerGemeldet = true;
					WaermebildVisierPlugin.Log.LogError("WaermebildVisier: " + fehler);
				}
			}
		}

		/// <summary>Copy the goggles' values to the sight camera - the same
		/// fields the game sets for a real thermal sight.</summary>
		private static void Uebernehmen(ThermalVision brille, ThermalVision visier)
		{
			visier.IsGlitch = brille.IsGlitch;
			visier.IsPixelated = brille.IsPixelated;
			visier.IsNoisy = brille.IsNoisy;
			visier.IsMotionBlurred = brille.IsMotionBlurred;
			visier.IsFpsStuck = brille.IsFpsStuck;
			visier.ThermalVisionUtilities = brille.ThermalVisionUtilities;
			visier.StuckFpsUtilities = brille.StuckFpsUtilities;
			visier.MotionBlurUtilities = brille.MotionBlurUtilities;
			visier.GlitchUtilities = brille.GlitchUtilities;
			visier.PixelationUtilities = brille.PixelationUtilities;
			visier.ChromaticAberrationThermalShift = brille.ChromaticAberrationThermalShift;
			visier.UnsharpBias = brille.UnsharpBias;
			visier.UnsharpRadiusBlur = brille.UnsharpRadiusBlur;
		}
	}
}
