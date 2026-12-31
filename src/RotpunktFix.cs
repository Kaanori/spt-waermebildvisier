// ---------------------------------------------------------------
//  RotpunktFix - red dot and holo sights with thermal goggles on
//
//  Read from the game's code and shaders (EFT 1.3.5, RenderStack):
//
//  1. The dot / reticle is drawn by the image effect CrosshairEffect
//     with the shader "Hidden/CrosshairEffect". Every pass of that
//     shader discards its pixels while the global value
//     _ThermalVisionOn is above 0. We switch the value off for the
//     draw calls of that effect only and back on right after.
//     This also brings back the reticle of magnified scopes.
//
//  2. The game's CrosshairEffectController listens to the goggles.
//     With thermal on and a red dot as the active sight it switches
//     the dot effect OFF and the sight's own renderer ON. That
//     renderer uses "CW FX/Collimator", which outputs solid black with
//     thermal on - the black window. We tell the controller that
//     thermal is off, so it behaves like without goggles: renderer
//     off, dot effect on (and the dot passes thanks to point 1).
// ---------------------------------------------------------------
using System;
using System.Reflection;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ThermalVisionStructure;
using SPTushonka.Reflection.Patching;

namespace WaermebildVisier
{
	internal class AbsehenPatch : ModulePatch
	{
		private static bool _offen;
		private static bool _fehlerGemeldet;

		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(CrosshairEffect), nameof(CrosshairEffect.Render));
		}

		[PatchPrefix]
		private static void Vorher(ImageEffectContext context)
		{
			_offen = false;
			try
			{
				if (!Steuerung.LinseFrei || context == null) return;
				var cb = context.CommandBuffer;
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
		private static void Nachher(ImageEffectContext context)
		{
			if (!_offen) return;
			_offen = false;
			try
			{
				var cb = context.CommandBuffer;
				if (cb != null) cb.SetGlobalFloat(ThermalVisionRenderer.ThermalVisionOnId, 1f);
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
			WaermebildVisierPlugin.Log.LogError("WaermebildVisier reticle: " + fehler);
		}
	}

	internal class PunktSteuerungPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(CrosshairEffectController), nameof(CrosshairEffectController.SetThermalVisionOn));
		}

		[PatchPrefix]
		private static void Vorher(ref bool isOn)
		{
			if (WaermebildVisierPlugin.Aktiv.Value) isOn = false;
		}
	}
}
