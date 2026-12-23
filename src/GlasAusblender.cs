#if SPT41
// ---------------------------------------------------------------
//  GlasAusblender - the red dot/holo glass covers the thermal image
//
//  FINDING (test 2026-09-22, EOTech): with LinseUndPunkt.cs the
//  reticle dot is back with thermal on - but the sight's window
//  is completely black, while you see the trees next to it. So the
//  glass is drawn like a solid, cold surface in the thermal image.
//  How exactly is in the glass's shader, and we can't
//  read that.
//
//  EXPERIMENT: while thermal is on, we move the renderer of the
//  active red dot glass to a layer that the main camera
//  does not draw. SSAAPropagator paints the reticle anyway - it
//  uses CommandBuffer.DrawRenderer, which doesn't check the layer.
//  When switched off, the old layer comes back.
//
//  DIAGNOSIS: if the black area is a DIFFERENT part than the
//  red dot glass, the experiment achieves nothing. So on the
//  first aim with thermal we write all parts of the sight to the log -
//  name, shader, layer - so that we find the right one.
// ---------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Text;
using EFT.CameraControl;
using UnityEngine;

namespace WaermebildVisier
{
	internal class GlasAusblender : MonoBehaviour
	{
		public GlasAusblender(IntPtr pointer) : base(pointer) { }

		private Renderer _ausgeblendet;
		private int _alteEbene;
		private readonly HashSet<int> _protokolliert = new HashSet<int>();
		private bool _fehlerGemeldet;

		private void LateUpdate()
		{
			try
			{
				CameraManager kameras = CameraManager.Instance;
				ThermalVision brille = kameras.ThermalVision;
				Camera haupt = kameras.Camera;
				bool waermeAn = WaermebildVisierPlugin.Aktiv.Value
					&& WaermebildVisierPlugin.GlasAusblenden.Value
					&& brille != null && brille.enabled && brille.On && haupt != null;
				Renderer glas = waermeAn && kameras.SSAA != null ? kameras.SSAA.GetCollimatorRenderer() : null;

				if (glas != _ausgeblendet)
				{
					Zurueck();
					if (glas != null)
					{
						int frei = FreieEbene(haupt);
						Protokollieren(glas, frei);
						if (frei >= 0)
						{
							_alteEbene = glas.gameObject.layer;
							glas.gameObject.layer = frei;
							_ausgeblendet = glas;
						}
					}
				}
			}
			catch (Exception fehler)
			{
				if (!_fehlerGemeldet)
				{
					_fehlerGemeldet = true;
					WaermebildVisierPlugin.Log.LogError("Glass hider: " + fehler);
				}
			}
		}

		private void OnDisable()
		{
			Zurueck();
		}

		private void Zurueck()
		{
			if (_ausgeblendet != null)
			{
				_ausgeblendet.gameObject.layer = _alteEbene;
			}
			_ausgeblendet = null;
		}

		/// <summary>A layer that the main camera does NOT draw. We leave out
		/// layer 0 (Default), it is almost always visible.</summary>
		private static int FreieEbene(Camera haupt)
		{
			for (int ebene = 31; ebene > 0; ebene--)
			{
				if ((haupt.cullingMask & (1 << ebene)) == 0)
				{
					return ebene;
				}
			}
			return -1;
		}

		private void Protokollieren(Renderer glas, int frei)
		{
			Transform wurzel = glas.transform;
			for (int i = 0; i < 3 && wurzel.parent != null; i++)
			{
				wurzel = wurzel.parent;
			}
			if (!_protokolliert.Add(wurzel.GetInstanceID()))
			{
				return;
			}

			StringBuilder text = new StringBuilder();
			text.AppendLine("Sight with thermal: red dot glass '" + glas.name + "' layer "
				+ glas.gameObject.layer + " -> " + frei + ", parts under '" + wurzel.name + "':");
			int anzahl = 0;
			foreach (Renderer teil in wurzel.GetComponentsInChildren<Renderer>(true))
			{
				if (++anzahl > 60)
				{
					text.AppendLine("   ... (truncated)");
					break;
				}
				text.Append("   ").Append(teil == glas ? "* " : "  ")
					.Append(Pfad(teil.transform, wurzel))
					.Append(" | layer ").Append(teil.gameObject.layer)
					.Append(" | an=").Append(teil.enabled && teil.gameObject.activeInHierarchy);
				foreach (Material material in teil.sharedMaterials)
				{
					if (material != null)
					{
						text.Append(" | ").Append(material.name).Append(" [")
							.Append(material.shader != null ? material.shader.name : "?")
							.Append(", Queue ").Append(material.renderQueue).Append("]");
					}
				}
				text.AppendLine();
			}
			WaermebildVisierPlugin.Log.LogInfo(text.ToString());
		}

		private static string Pfad(Transform teil, Transform wurzel)
		{
			string pfad = teil.name;
			while (teil != wurzel && teil.parent != null)
			{
				teil = teil.parent;
				pfad = teil.name + "/" + pfad;
			}
			return pfad;
		}
	}
}
#endif
