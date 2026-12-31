// ---------------------------------------------------------------
//  FensterGlas - optional: see through window glass in thermal
//
//  Read from the game's shaders (EFT 1.3.5): two glass shaders have a
//  fixed thermal branch. While the global value _ThermalVisionOn is
//  above 0 they paint the pane solid black, and the thermal pass
//  shows that as a cold, closed surface.
//
//  A value set on a material wins over the global one. With the
//  option on we set _ThermalVisionOn = 0 on the materials that use
//  these shaders, so the panes keep their normal transparent look and
//  the thermal image shows what is behind them. These are a few
//  shared materials, searched once per scene - never per frame.
//
//  Note: once a material carries the value it cannot be removed
//  again. With the option switched off afterwards we keep the value
//  in step with the goggles instead.
// ---------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WaermebildVisier
{
	internal static class FensterGlas
	{
		private static readonly string[] GlasShader =
		{
			"p0/Transparent/Reflective/Specular",
			"Global Fog/Transparent Reflective Specular",
		};

		private static readonly int WertId = Shader.PropertyToID("_ThermalVisionOn");
		private static readonly List<Material> _liste = new List<Material>();
		private static bool _veraltet = true;
		private static bool _beruehrt;
		private static float _gesetzt = -1f;
		private static bool _fehlerGemeldet;

		internal static void Starten()
		{
			SceneManager.add_sceneLoaded(new Action<Scene, LoadSceneMode>((s, m) => { _veraltet = true; }));
		}

		/// <summary>Called once per frame from the main thermal controller.</summary>
		internal static void Abgleich(bool brilleAn)
		{
			try
			{
				bool option = WaermebildVisierPlugin.Fensterglas.Value && WaermebildVisierPlugin.Aktiv.Value;
				if (!option && !_beruehrt) return;

				if (option && brilleAn && _veraltet) Sammeln();

				float wert = option ? 0f : (brilleAn ? 1f : 0f);
				if (wert == _gesetzt) return;
				_gesetzt = wert;
				for (int i = 0; i < _liste.Count; i++)
				{
					var m = _liste[i];
					if (m != null) m.SetFloat(WertId, wert);
				}
			}
			catch (Exception fehler)
			{
				if (_fehlerGemeldet) return;
				_fehlerGemeldet = true;
				WaermebildVisierPlugin.Log.LogError("WaermebildVisier window glass: " + fehler);
			}
		}

		private static void Sammeln()
		{
			_veraltet = false;
			_gesetzt = -1f; // new materials need the value too
			var bekannt = new HashSet<int>();
			for (int i = 0; i < _liste.Count; i++)
			{
				if (_liste[i] != null) bekannt.Add(_liste[i].GetInstanceID());
			}
			_liste.RemoveAll(m => m == null);

			int[] zahl = new int[GlasShader.Length];
			Material[] alle = Resources.FindObjectsOfTypeAll<Material>();
			for (int i = 0; i < alle.Length; i++)
			{
				var m = alle[i];
				if (m == null) continue;
				var sh = m.shader;
				if (sh == null) continue;
				string name = sh.name;
				for (int k = 0; k < GlasShader.Length; k++)
				{
					if (name != GlasShader[k]) continue;
					zahl[k]++;
					if (bekannt.Add(m.GetInstanceID())) _liste.Add(m);
					break;
				}
			}
			_beruehrt = _beruehrt || _liste.Count > 0;

			string text = "";
			for (int k = 0; k < GlasShader.Length; k++) text += (k > 0 ? ", " : "") + zahl[k] + " x '" + GlasShader[k] + "'";
			WaermebildVisierPlugin.Log.LogInfo("WaermebildVisier: window glass materials made see-through in thermal: " + text
				+ " | breakable windows use: " + Scheiben());
		}

		// Which shaders the breakable windows of this map really use - for bug reports.
		private static string Scheiben()
		{
			try
			{
				var fenster = UnityEngine.Object.FindObjectsOfType<EFT.Interactive.WindowBreaker>();
				var zaehler = new Dictionary<string, int>();
				for (int i = 0; i < fenster.Length; i++)
				{
					var f = fenster[i];
					if (f == null) continue;
					var r = f.Renderer;
					var m = r != null ? r.sharedMaterial : null;
					string name = m != null && m.shader != null ? m.shader.name : "(none)";
					zaehler.TryGetValue(name, out int n);
					zaehler[name] = n + 1;
				}
				string text = "";
				foreach (var paar in zaehler)
				{
					if (text.Length > 400) break;
					text += paar.Value + " x '" + paar.Key + "'; ";
				}
				return text.Length > 0 ? text : "none found";
			}
			catch (Exception fehler)
			{
				return "not readable (" + fehler.GetType().Name + ")";
			}
		}
	}
}
