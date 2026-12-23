#if SPT41
// ---------------------------------------------------------------
//  LinseUndPunkt - reticle dot and lens image with thermal too
//
//  THE ACTUAL LOCK: after anti-aliasing,
//  SSAAPropagator draws two things into the finished image in a
//  separate step ("OutputOptic"): the lens image of a scope and the
//  reticle dot of red dot/holo sights. The whole step depends on
//
//      if (!_thermalVisionIsOn && (_opticLensRenderer != null || _collimatorRenderer != null))
//
//  So with thermal it is skipped entirely: with a red dot you see
//  the world through the glass but no dot - with a scope the
//  whole lens image is missing.
//
//  WHAT WE DO: in OnRenderImage and FillCommandBuffer
//  _thermalVisionIsOn is read TWICE each. The FIRST place is this
//  lock - we redirect it to SperreAktiv(). The SECOND switches
//  the thermal filter for the whole image and stays as it is. That way
//  lens and dot simply go through the filter like the
//  rest of the image.
// ---------------------------------------------------------------
using SPTushonka.Reflection.Patching;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace WaermebildVisier
{
	internal class LinseUndPunktPatch : ModulePatch
	{
		private static readonly FieldInfo WaermeFeld =
			AccessTools.Field(typeof(SSAAPropagator), nameof(SSAAPropagator._thermalVisionIsOn));

		private static IEnumerable<MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(SSAAPropagator), nameof(SSAAPropagator.OnRenderImage));
			yield return AccessTools.Method(typeof(SSAAPropagator), nameof(SSAAPropagator.FillCommandBuffer));
		}

		/// <summary>Replacement for the first check: true means "do NOT draw
		/// lens and dot". With the mod active we never lock.</summary>
		public static bool SperreAktiv(SSAAPropagator propagator)
		{
			return propagator._thermalVisionIsOn && !WaermebildVisierPlugin.Aktiv.Value;
		}

		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> befehle, MethodBase methode)
		{
			bool ersetzt = false;
			foreach (CodeInstruction befehl in befehle)
			{
				if (!ersetzt && befehl.LoadsField(WaermeFeld))
				{
					// The instance is already on the stack (ldarg.0 before it) -
					// instead of reading the field, we pass it to SperreAktiv.
					ersetzt = true;
					yield return new CodeInstruction(OpCodes.Call,
						AccessTools.Method(typeof(LinseUndPunktPatch), nameof(SperreAktiv))).MoveLabelsFrom(befehl);
					continue;
				}
				yield return befehl;
			}
			if (ersetzt)
			{
				WaermebildVisierPlugin.Log.LogInfo("Optic lock on thermal lifted in " + methode.Name);
			}
			else
			{
				WaermebildVisierPlugin.Log.LogError("Optic lock NOT found in " + methode.Name + " - game version changed?");
			}
		}
	}
}
#endif
