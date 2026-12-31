// ---------------------------------------------------------------
//  WaermebildVisier - the thermal goggles work through the scope too
//
//  HOW THE GAME DOES IT (EFT 1.3.5 / SPT 5.0, new render stack):
//  thermal vision is a feature of RenderStack.dll. The game drives it
//  through ThermalVisionController objects - one for the main camera
//  (goggles, _isOptic = false) and one for the sight camera
//  (_isOptic = true). Whenever you aim through a sight that is not a
//  thermal sight itself, the game calls Switch(false) on the sight
//  controller. So the scope shows a normal image although the goggles
//  are on.
//
//  WHAT WE DO HERE: while the goggles are on, we turn that
//  Switch(false) into Switch(true) and give the sight camera the
//  state of the goggles. When the goggles go off, we switch the sight
//  camera off again - but only if WE switched it on. Real thermal
//  sights (FLIR, REAP-IR) are switched on by the game itself and are
//  none of our business.
//
//  "Clear thermal image": the state made from the goggles gets
//  pixelation, noise, glitches, motion blur and the low frame rate
//  removed before it is applied.
//
//  We only patch ThermalVisionController. The methods of the render
//  stack feature itself share their body with other methods (SPT0003)
//  and must not be patched - calling them is fine.
// ---------------------------------------------------------------
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT.CameraControl;
using EFT.InventoryLogic;
using RenderStackStructure.ThermalVisionStructure;
using UnityEngine.SceneManagement;
using HarmonyLib;

namespace WaermebildVisier
{
	[BepInPlugin("com.kaan.waermebildvisier", "WaermebildVisier", "2.0.1")]
	public class WaermebildVisierPlugin : BasePlugin
	{
		internal static new ManualLogSource Log;
		internal static ConfigEntry<bool> Aktiv;
#if SPT41
		internal static ConfigEntry<bool> GlasAusblenden;
#endif
		internal static ConfigEntry<bool> ZaunReparieren;
		internal static ConfigEntry<bool> Klar;
		internal static ConfigEntry<bool> Fensterglas;
#if DIAG
		internal static ConfigEntry<int> LinsenModus;
		internal static ConfigEntry<bool> OptikZwang;
		internal static ConfigEntry<int> OptikWeg;
		internal static ConfigEntry<bool> LinsenReihe;
		internal static ConfigEntry<float> OptikFade;
		internal static ConfigEntry<float> OptikFarbe;
		internal static ConfigEntry<float> OptikMinTemp;
		internal static ConfigEntry<float> OptikRampe;
#endif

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
			Fensterglas = Config.Bind("General", "See through window glass in thermal", false,
				"Off by default: real thermal devices cannot see through glass. When on, window panes no longer show as closed surfaces in the thermal image of the goggles and of the scope.");
			Klar = Config.Bind("General", "Clear thermal image", true,
				"Thermal goggles show a clean image: no pixelation, noise, glitches, motion blur or low frame rate. Also applies to the image in the scope. Thermal sights (FLIR, REAP-IR) keep their own look. Takes effect the next time the goggles are switched on.");
#if DIAG
			LinsenModus = Config.Bind("Diagnostics", "Lens draw point (test)", 1,
				new ConfigDescription("TEST ONLY. Where the scope lens image is drawn while the goggles are on. 0 = game default, 1 = at the thermal draw point, 2 = next point after it, 3 = last point of the same camera event, 4 = at the thermal noise point, 5 = PostEffect, 6 = AfterEverything, 7 = game default point, but with the global thermal value switched off for the lens. Change it while aiming and watch the scope.",
					new AcceptableValueRange<int>(0, 7)));
			OptikWeg = Config.Bind("Diagnostics", "Scope thermal method (test)", 2,
				new ConfigDescription("TEST ONLY. How the scope camera is switched to thermal. 0 = state + Switch (old), 1 = also hand the goggles template to the scope controller, 2 = also activate the render feature directly, 3 = also SetImmediate.",
					new AcceptableValueRange<int>(0, 3)));
			OptikFade = Config.Bind("Diagnostics", "Scope image: depth fade factor (test)", 0f,
				new ConfigDescription("TEST ONLY. Fog of the thermal image inside the scope. 1 = same as the goggles, 0 = no fog.", new AcceptableValueRange<float>(0f, 2f)));
			OptikFarbe = Config.Bind("Diagnostics", "Scope image: scene brightness factor (test)", 1f,
				new ConfigDescription("TEST ONLY. Multiplies how strongly the scene itself shows in the scope's thermal image. 1 = same as the goggles.", new AcceptableValueRange<float>(0f, 6f)));
			OptikMinTemp = Config.Bind("Diagnostics", "Scope image: minimum temperature offset (test)", 0f,
				new ConfigDescription("TEST ONLY. Added to the minimum temperature value of the scope's thermal image. 0 = same as the goggles.", new AcceptableValueRange<float>(-1f, 1f)));
			OptikRampe = Config.Bind("Diagnostics", "Scope image: ramp shift offset (test)", 0f,
				new ConfigDescription("TEST ONLY. Added to the ramp shift of the scope's thermal image. 0 = same as the goggles.", new AcceptableValueRange<float>(-1f, 1f)));
			LinsenReihe = Config.Bind("Diagnostics", "Lens draw point: try all while aiming (test)", true,
				"TEST ONLY. While aiming through a scope with the goggles on, every new aim uses the next lens draw point (0, 5, 6, 3, then again 0) and a picture is saved.");
			OptikZwang = Config.Bind("Diagnostics", "Scope thermal forced (test)", true,
				"TEST ONLY. On: the mod switches the thermal image of the scope camera on while the goggles are on. Off: the scope camera is left as the game sets it.");
#endif
			SettingsMigration.Run(Config, Log,
				("Allgemein", "Aktiv", Aktiv),
				("Allgemein", "Fix see-through fences in thermal (game shader bug)", ZaunReparieren));
#if SPT41
			gameObject.AddComponent<GlasAusblender>();
#endif
			new ControllerUpdatePatch().Enable();
			new ControllerSwitchPatch().Enable();
			new ControllerApplySettingsPatch().Enable();
			new ControllerDisposePatch().Enable();
			new LinsePatch().Enable();
			new AbsehenPatch().Enable();
			new PunktSteuerungPatch().Enable();
			// 5.0-CHECK: red dot / holo reticle with thermal on - LinseUndPunkt and GlasAusblender (4.1) hooked
			// into SSAAPropagator, which is empty in 5.0. Whether the new ScopeOverlay still needs help is open.
			SceneManager.add_sceneLoaded(new Action<UnityEngine.SceneManagement.Scene, LoadSceneMode>((sz, m) => Steuerung.Zuruecksetzen()));
			ZaunFix.Starten();
			FensterGlas.Starten();
#if DIAG
			Diagnose.Starten();
#endif
			Log.LogInfo("WaermebildVisier loaded");
		}
	}

	internal static class Steuerung
	{
		private static ThermalVisionController _haupt;
		private static ThermalVisionController _optik;
		// Template of the goggles - the same object the game gave to the main camera.
		private static IThermalVisionComponentTemplate _vorlage;
		// Did WE switch on the sight camera's thermal? Only then do we switch it off again.
		private static bool _vonUns;
		// True while we call Switch ourselves - then our own prefix keeps out.
		private static bool _intern;
		private static bool _fehlerGemeldet;
#if DIAG
		private static int _wegBenutzt = -1;
		private static string _bildBenutzt;

		internal static string BildSignatur()
		{
			return "fade" + WaermebildVisierPlugin.OptikFade.Value.ToString("0.00") + "-scene" + WaermebildVisierPlugin.OptikFarbe.Value.ToString("0.00")
				+ "-min" + WaermebildVisierPlugin.OptikMinTemp.Value.ToString("0.00") + "-ramp" + WaermebildVisierPlugin.OptikRampe.Value.ToString("0.00");
		}
#endif

		internal static ThermalVisionController Haupt => _haupt;

		/// <summary>Goggles on and mod enabled: the scope lens must be drawn although thermal vision is on.</summary>
		internal static bool LinseFrei => BrilleAn();

		internal static void Zuruecksetzen()
		{
			_haupt = null;
			_optik = null;
			_vorlage = null;
			_vonUns = false;
		}

		private static bool Gleich(ThermalVisionController a, ThermalVisionController b)
		{
			return a != null && b != null && a.Pointer == b.Pointer;
		}

		private static bool BrilleAn()
		{
			return WaermebildVisierPlugin.Aktiv.Value && _haupt != null && _haupt.On;
		}

		/// <summary>Runs once per frame and controller: remember who is who, keep the fence fix in step.</summary>
		internal static void Gesehen(ThermalVisionController c)
		{
			try
			{
				if (c._isOptic)
				{
					if (!Gleich(_optik, c)) _optik = c;
				}
				else if (!Gleich(_haupt, c))
				{
					_haupt = c;
				}
				ZaunFix.Setzen((_haupt != null && _haupt.On) || (_optik != null && _optik.On));
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		internal static void Entsorgt(ThermalVisionController c)
		{
			if (Gleich(_haupt, c)) _haupt = null;
			if (Gleich(_optik, c))
			{
				_optik = null;
				_vonUns = false;
			}
		}

		/// <summary>The game hands a template to a controller. We keep the one of the goggles.</summary>
		internal static void VorlageGesetzt(ThermalVisionController c, IThermalVisionComponentTemplate vorlage)
		{
			try
			{
				if (c._isOptic || vorlage == null) return;
				_haupt = c;
				_vorlage = vorlage;
				if (WaermebildVisierPlugin.Klar.Value) Anwenden(c);
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		/// <summary>Before the game switches a controller. For the sight camera we may turn "off" into "on".</summary>
		internal static void VorSchalten(ThermalVisionController c, ref bool on)
		{
			try
			{
				if (_intern || !c._isOptic) return;
				_optik = c;
#if DIAG
				if (!WaermebildVisierPlugin.OptikZwang.Value)
				{
					_vonUns = false;
					return;
				}
#endif
				if (on || !BrilleAn())
				{
					// on: a real thermal sight - the game handles it. Goggles off: nothing to do.
					_vonUns = false;
					return;
				}
				Anwenden(c);
				on = true;
#if DIAG
				_wegBenutzt = -1; // the per-frame check then redoes it with the chosen test method
#endif
				if (!_vonUns)
				{
					WaermebildVisierPlugin.Log.LogInfo("Goggles on - thermal image in the sight too");
				}
				_vonUns = true;
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		/// <summary>After the game switched a controller. If it was the goggles, the sight camera follows.</summary>
		internal static void NachSchalten(ThermalVisionController c, bool on)
		{
			try
			{
				if (_intern || c._isOptic) return;
				_haupt = c;
				if (on && WaermebildVisierPlugin.Klar.Value) Anwenden(c);
				if (_optik == null) return;
				bool mit = on && WaermebildVisierPlugin.Aktiv.Value;
#if DIAG
				mit = mit && WaermebildVisierPlugin.OptikZwang.Value;
#endif
				if (mit)
				{
					if (!_optik.On)
					{
						Anwenden(_optik);
						Schalten(_optik, true);
						_vonUns = true;
					}
				}
				else if (_vonUns)
				{
					Schalten(_optik, false);
					_vonUns = false;
				}
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

#if DIAG
		/// <summary>Test only: follow the F12 switch "Scope thermal forced" while in raid.</summary>
		internal static void Abgleich()
		{
			try
			{
				if (_optik == null || _haupt == null || _optik.InProcessSwitching) return;
				bool soll = BrilleAn() && WaermebildVisierPlugin.OptikZwang.Value;
				if (soll && _optik.On && _bildBenutzt != BildSignatur()) Anwenden(_optik); // sliders moved
				if (soll && _optik.On && _vonUns && _wegBenutzt != WaermebildVisierPlugin.OptikWeg.Value)
				{
					// method changed in F12: off and on again with the new method
					Schalten(_optik, false);
					Anwenden(_optik);
					Schalten(_optik, true);
					return;
				}
				if (soll && _optik.On && !_vonUns && _wegBenutzt != WaermebildVisierPlugin.OptikWeg.Value)
				{
					Schalten(_optik, true);
					_vonUns = true;
					return;
				}
				if (soll && !_optik.On)
				{
					Anwenden(_optik);
					Schalten(_optik, true);
					_vonUns = true;
				}
				else if (!soll && _vonUns && _optik.On)
				{
					Schalten(_optik, false);
					_vonUns = false;
				}
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}
#endif

		private static void Schalten(ThermalVisionController c, bool on)
		{
			_intern = true;
			try
			{
#if DIAG
				int weg = WaermebildVisierPlugin.OptikWeg.Value;
				_wegBenutzt = weg;
				if (on && c._isOptic && weg >= 1 && _vorlage != null)
				{
					bool ok = c.ApplySettings(_vorlage);
					Anwenden(c);
					WaermebildVisierPlugin.Log.LogInfo("[DIAG] method " + weg + ": ApplySettings on scope controller -> " + ok);
				}
				c.Switch(on);
				if (c._isOptic && weg >= 2 && c._thermalVision != null)
				{
					if (on) c._thermalVision.Activate(c._cameraType); else c._thermalVision.Deactivate(c._cameraType);
				}
				if (c._isOptic && weg >= 3) c.SetImmediate(on);
				return;
#else
				// The scope camera has its own thermal controller. Switch() alone leaves its
				// renderer inactive on SPT 5.0, so it gets the goggles' settings and is
				// activated directly (tested in game as "method 3").
				if (on && c._isOptic && _vorlage != null)
				{
					c.ApplySettings(_vorlage);
					Anwenden(c);
				}
				c.Switch(on);
				if (c._isOptic)
				{
					var kern = c._thermalVision;
					if (kern != null)
					{
						if (on) kern.Activate(c._cameraType); else kern.Deactivate(c._cameraType);
					}
					c.SetImmediate(on);
				}
#endif
			}
			finally
			{
				_intern = false;
			}
		}

		/// <summary>Give a camera the state of the goggles - the same call the game makes itself.</summary>
		private static void Anwenden(ThermalVisionController c)
		{
			if (_vorlage == null) return;
			var kern = c._thermalVision;
			if (kern == null) return;
			ThermalVisionState zustand = ThermalVisionStateMapper.Map(_vorlage);
			if (zustand == null) return;
			if (WaermebildVisierPlugin.Klar.Value)
			{
				zustand._IsPixelated_k__BackingField = false;
				zustand._IsNoisy_k__BackingField = false;
				zustand._NoiseIntensity_k__BackingField = 0f;
				zustand._IsGlitch_k__BackingField = false;
				zustand._IsMotionBlurred_k__BackingField = false;
				zustand._IsFpsStuck_k__BackingField = false;
			}
#if DIAG
			if (c._isOptic)
			{
				zustand._DepthFade_k__BackingField = zustand.DepthFade * WaermebildVisierPlugin.OptikFade.Value;
				var w = zustand.ValuesCoefs;
				if (w != null)
				{
					// a new object - the one from the template belongs to the goggles too
					zustand._ValuesCoefs_k__BackingField = new RenderStackStructure.ThermalVisionStructure.ValuesCoefs(
						w.MainTexColorCoef * WaermebildVisierPlugin.OptikFarbe.Value,
						w.MinimumTemperatureValue + WaermebildVisierPlugin.OptikMinTemp.Value,
						w.RampShift + WaermebildVisierPlugin.OptikRampe.Value);
				}
				_bildBenutzt = BildSignatur();
			}
#endif
			kern.ApplyState(c._cameraType, zustand);
#if DIAG
			Diagnose.Angewendet(c, zustand);
#endif
		}

		private static void Melden(Exception fehler)
		{
			if (_fehlerGemeldet) return;
			_fehlerGemeldet = true;
			WaermebildVisierPlugin.Log.LogError("WaermebildVisier: " + fehler);
		}
	}

	// Why the scope lens was a flat grey area with the goggles on:
	// the lens shader "Hidden/ScopeLens" discards every pixel while the global
	// shader value _ThermalVisionOn is above 0, and the goggles keep it at 1 for
	// the whole frame of the main camera. The game records the lens draw calls
	// anew every frame in RecordLens. We put "value = 0" in front of them and
	// "value = 1" behind them, so only the lens is drawn as if thermal were off.
	internal class LinsePatch : ModulePatch
	{
		private static bool _offen;
		private static bool _fehlerGemeldet;

		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer),
				nameof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer.RecordLens));
		}

		[PatchPrefix]
		private static void Vorher(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer __instance)
		{
			_offen = false;
			try
			{
				if (!Steuerung.LinseFrei) return;
				var cb = __instance._lensCommandBuffer;
				if (cb == null) return;
				cb.SetGlobalFloat(ThermalVisionRenderer.ThermalVisionOnId, 0f);
				_offen = true;
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		[PatchPostfix]
		private static void Nachher(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer __instance)
		{
			if (!_offen) return;
			_offen = false;
			try
			{
				var cb = __instance._lensCommandBuffer;
				if (cb != null) cb.SetGlobalFloat(ThermalVisionRenderer.ThermalVisionOnId, 1f);
#if DIAG
				Diagnose.LinseFreigegeben();
#endif
			}
			catch (Exception fehler)
			{
				Melden(fehler);
			}
		}

		private static void Melden(Exception fehler)
		{
			if (_fehlerGemeldet) return;
			_fehlerGemeldet = true;
			WaermebildVisierPlugin.Log.LogError("WaermebildVisier lens: " + fehler);
		}
	}

	internal class ControllerUpdatePatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.Update));
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance)
		{
			Steuerung.Gesehen(__instance);
			if (__instance == Steuerung.Haupt) FensterGlas.Abgleich(Steuerung.LinseFrei);
#if DIAG
			Diagnose.ControllerUpdate(__instance);
#endif
		}
	}

	internal class ControllerSwitchPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.Switch));
		}

		[PatchPrefix]
		private static void Vorher(ThermalVisionController __instance, ref bool on)
		{
#if DIAG
			bool gewollt = on;
#endif
			Steuerung.VorSchalten(__instance, ref on);
#if DIAG
			Diagnose.ControllerRuf(__instance, "Switch", gewollt, on);
#endif
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance, bool on)
		{
			Steuerung.NachSchalten(__instance, on);
		}
	}

	internal class ControllerApplySettingsPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.ApplySettings));
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance, IThermalVisionComponentTemplate template)
		{
#if DIAG
			Diagnose.Vorlage(__instance, template);
#endif
			Steuerung.VorlageGesetzt(__instance, template);
		}
	}

	internal class ControllerDisposePatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.Dispose));
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance)
		{
			Steuerung.Entsorgt(__instance);
		}
	}
}
