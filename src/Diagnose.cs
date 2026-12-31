#if DIAG
// ---------------------------------------------------------------
//  Diagnose - only in builds with -p:Diag=true, never in a release.
//
//  EFT 1.3.5 (SPT 5.0) moved thermal vision into a new render stack
//  (RenderStack.dll, ThermalVisionController). IL2CPP gives us no method
//  bodies, so this file only WATCHES what the game really does in a raid
//  and writes it to BepInEx/LogOutput.log with the prefix [DIAG]:
//   - which thermal objects exist and when they switch
//   - whether the old ThermalVision component still runs at all
//   - what sits on the main camera and on the sight camera
//   - which fence shaders are in the scene
//  Everything is logged on change only, so the log stays small.
// ---------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using EFT.CameraControl;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.ScopeMaskRenderingStructure;
using Il2CppInterop.Runtime.InteropTypes;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WaermebildVisier
{
	internal static class Diagnose
	{
		private static readonly Dictionary<IntPtr, string> _controller = new Dictionary<IntPtr, string>();
		private static readonly Dictionary<IntPtr, int> _controllerNr = new Dictionary<IntPtr, int>();
		private static readonly HashSet<string> _fehler = new HashSet<string>();

		private static int _zController, _zPunkt, _zPunktMaske;
		private static float _naechsterTakt;
		private static string _letzterTakt;
		private static bool _hauptGemeldet, _irgendeinerAn;

		private static void L(string text)
		{
			WaermebildVisierPlugin.Log.LogInfo("[DIAG] " + text);
		}

		private static void Fehler(string wo, Exception fehler)
		{
			if (_fehler.Add(wo))
			{
				WaermebildVisierPlugin.Log.LogError("[DIAG] " + wo + ": " + fehler);
			}
		}

		internal static void Starten()
		{
			SceneManager.add_sceneLoaded(new Action<Scene, LoadSceneMode>((s, m) =>
			{
				_hauptGemeldet = false;
				_ordnungGemeldet = false;
				_zielModus = -1;
				L("scene loaded: " + s.name);
			}));
			new DiagControllerStartSwitchPatch().Enable();
			new DiagControllerSetImmediatePatch().Enable();
			new DiagLinsePatch().Enable();
			new DiagThermalRenderPatch().Enable();
			new DiagPunktPatch().Enable();
			new DiagPunktMaskePatch().Enable();
			L("diagnostic build active");
		}

		/// <summary>Real IL2CPP type of an object, also behind an interface.</summary>
		private static string Typ(object o)
		{
			if (o == null) return "null";
			try
			{
				if (o is Il2CppObjectBase b)
				{
					if (b.Pointer == IntPtr.Zero) return "null";
					return b.Cast<Il2CppSystem.Object>().GetIl2CppType().FullName;
				}
				return o.GetType().FullName;
			}
			catch (Exception fehler)
			{
				return "?" + fehler.GetType().Name;
			}
		}

		// ---------- new system: ThermalVisionController ----------

		internal static void ControllerUpdate(ThermalVisionController c)
		{
			try
			{
				_zController++;
				if (!c._isOptic)
				{
					Steuerung.Abgleich();
					Aufnahme();
				}
				IntPtr p = c.Pointer;
				bool an = c.On;
				string zustand = "isOptic=" + c._isOptic + " On=" + an + " Enabled=" + c.Enabled
					+ " Switching=" + c.InProcessSwitching
					+ " cameraType=" + Text(c._cameraType)
					+ " renderStackThermal=" + Typ(c._thermalVision);
				if (!_controller.TryGetValue(p, out string alt))
				{
					_controllerNr[p] = _controllerNr.Count + 1;
					L("NEW ThermalVisionController #" + _controllerNr[p] + ": " + zustand);
				}
				else if (alt != zustand)
				{
					L("ThermalVisionController #" + _controllerNr[p] + " changed: " + zustand);
				}
				_controller[p] = zustand;
				if (an)
				{
					_irgendeinerAn = true;
					if (!_hauptGemeldet)
					{
						_hauptGemeldet = true;
						AlleKameras();
						Kamera("main", Camera.main);
						Zaun();
					}
				}
				Takt();
			}
			catch (Exception fehler)
			{
				Fehler("ControllerUpdate", fehler);
			}
		}

		internal static void ControllerRuf(ThermalVisionController c, string methode, bool gewollt, bool tatsaechlich)
		{
			try
			{
				_controllerNr.TryGetValue(c.Pointer, out int nr);
				L("call ThermalVisionController #" + nr + "." + methode + "(" + gewollt + ")"
					+ (gewollt != tatsaechlich ? " -> changed by us to " + tatsaechlich : "") + " isOptic=" + c._isOptic);
			}
			catch (Exception fehler)
			{
				Fehler("ControllerRuf", fehler);
			}
		}

		internal static void Vorlage(ThermalVisionController c, EFT.InventoryLogic.IThermalVisionComponentTemplate vorlage)
		{
			try
			{
				_controllerNr.TryGetValue(c.Pointer, out int nr);
				L("call ThermalVisionController #" + nr + ".ApplySettings(" + Typ(vorlage) + ") isOptic=" + c._isOptic);
			}
			catch (Exception fehler)
			{
				Fehler("Vorlage", fehler);
			}
		}

		internal static void Angewendet(ThermalVisionController c, RenderStackStructure.ThermalVisionStructure.ThermalVisionState z)
		{
			try
			{
				_controllerNr.TryGetValue(c.Pointer, out int nr);
				L("we applied goggles state to #" + nr + " isOptic=" + c._isOptic + ": pixelated=" + z.IsPixelated
					+ " noisy=" + z.IsNoisy + " glitch=" + z.IsGlitch + " motionBlur=" + z.IsMotionBlurred
					+ " fpsStuck=" + z.IsFpsStuck + " depthFade=" + z.DepthFade
					+ " mainTexCoef=" + (z.ValuesCoefs != null ? z.ValuesCoefs.MainTexColorCoef : -1f)
					+ " minTemp=" + (z.ValuesCoefs != null ? z.ValuesCoefs.MinimumTemperatureValue : -1f)
					+ " rampShift=" + (z.ValuesCoefs != null ? z.ValuesCoefs.RampShift : -1f)
					+ " palette=" + z.CurrentRampPalette);
			}
			catch (Exception fehler)
			{
				Fehler("Angewendet", fehler);
			}
		}

		internal static void Punkt() { _zPunkt++; }
		internal static void PunktMaske() { _zPunktMaske++; }

		private static string Text(Il2CppSystem.Object o)
		{
			if (o == null) return "null";
			try
			{
				return o.ToString() + " (" + Typ(o) + ")";
			}
			catch (Exception fehler)
			{
				return "?" + fehler.GetType().Name;
			}
		}

		// ---------- experiment: where the scope lens image is drawn ----------
		//  With the goggles on the scope lens is black. Guess: the main
		//  camera's thermal pass builds its picture from the G-buffer and so
		//  paints over the lens image that was drawn before it. Here we move
		//  the lens command buffer of the main camera to a later injection
		//  point while the goggles are on - which one is chosen in F12.

		private static IntPtr _linseProfil;
		private static InjectionPoint _linseOriginal;
		private static InjectionPoint _linseAktuell;
		private static string _letzteLinse;
		private static bool _ordnungGemeldet;
		private static int _zielModus = -1;
		private static bool _huelleAn;
		private static InjectionPoint _huellePunkt;
		private static UnityEngine.Rendering.CommandBuffer _huelleAus;
		private static UnityEngine.Rendering.CommandBuffer _huelleEin;
		private static InjectionPoint _zielCache;

		// ---------- thermal renderer per camera ----------

		private static readonly Dictionary<IntPtr, string> _renderer = new Dictionary<IntPtr, string>();

		internal static void ThermalRender(RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer r)
		{
			try
			{
				FeatureContext ctx = r._featureContext;
				var rs = r._runtimeSettings;
				string z = "camera '" + (ctx != null ? ctx.CameraName : "?") + "' type=" + (ctx != null && ctx.CameraType != null ? ctx.CameraType.name : "?")
					+ " isActive=" + r._isActive + " state=" + (r._activeState != null) + " ramp=" + (rs != null && rs.RampTexture != null ? rs.RampTexture.name : "null")
					+ " thermalCb=" + (r._thermalVisionCb != null) + " material=" + (r._material != null);
				if (!_renderer.TryGetValue(r.Pointer, out string alt) || alt != z)
				{
					_renderer[r.Pointer] = z;
					L("thermal renderer: " + z);
				}
			}
			catch (Exception fehler)
			{
				Fehler("ThermalRender", fehler);
			}
		}

		// ---------- pictures: what does the scope camera really deliver? ----------

		private static IOpticSight _sicht;
		private static bool _zielt;
		private static Material _linsenMaterial;
		private static string _aufnahmeSchluessel;
		private static float _zielSeit = -1f;
		private static int _reiheIndex = -1;
		private static readonly int[] _reihe = { 7, 0, 7, 0 };
		private static int _zielBilder;
		private static int _serienBilder;

		/// <summary>Lens draw point in use: the F12 value, or - while aiming with the sweep on - one after the other.</summary>
		private static int Modus()
		{
			// the sweep now only takes pictures - the lens fix itself is in LinsePatch
			return WaermebildVisierPlugin.LinsenModus.Value;
		}
		private static Camera _optikKamera;
		private static string _letzteLage;
		private static float _aufnahmeSeit;
		private static readonly HashSet<string> _aufgenommen = new HashSet<string>();

		private static string Tex(Texture t)
		{
			if (t == null) return "null";
			RenderTexture rt = t.TryCast<RenderTexture>();
			return "'" + t.name + "' " + t.width + "x" + t.height + (rt != null ? " RT " + rt.format : " " + Typ(t));
		}

		private static string Speichern(Texture quelle, string datei)
		{
			if (quelle == null) return "null";
			int w = Math.Min(quelle.width, 1024), h = Math.Min(quelle.height, 1024);
			RenderTexture tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
			RenderTexture vorher = RenderTexture.active;
			Texture2D bild = null;
			try
			{
				Graphics.Blit(quelle, tmp);
				RenderTexture.active = tmp;
				bild = new Texture2D(w, h, TextureFormat.RGBA32, false);
				bild.ReadPixels(new Rect(0, 0, w, h), 0, 0);
				bild.Apply();
				Color m = bild.GetPixel(w / 2, h / 2), a = bild.GetPixel(w / 4, h / 4), b = bild.GetPixel(3 * w / 4, h / 2);
				byte[] png = ImageConversion.EncodeToPNG(bild);
				System.IO.File.WriteAllBytes(datei, png);
				return "center=" + m + " quarter=" + a + " right=" + b + " -> " + System.IO.Path.GetFileName(datei);
			}
			finally
			{
				RenderTexture.active = vorher;
				RenderTexture.ReleaseTemporary(tmp);
				if (bild != null) UnityEngine.Object.Destroy(bild);
			}
		}

		/// <summary>Once per combination (goggles, forced, lens mode), 1.5 s after aiming through a scope.</summary>
		private static void Aufnahme()
		{
			try
			{
				ThermalVisionController haupt = Steuerung.Haupt;
				if (haupt == null) return;
				// The scope camera - looked up again only when it is gone.
				if (_optikKamera == null)
				{
					var suche = Camera.allCameras;
					for (int i = 0; i < suche.Length; i++)
					{
						if (suche[i] != null && suche[i].name.Contains("Optic")) _optikKamera = suche[i];
					}
				}
				bool kameraAn = _optikKamera != null && _optikKamera.enabled && _optikKamera.gameObject.activeInHierarchy;
				string lage = "scope camera " + (_optikKamera == null ? "missing" : (kameraAn ? "on" : "off"))
					+ " | overlay sight " + (_sicht == null ? "null" : ("set enabled=" + _zielt));
				if (lage != _letzteLage)
				{
					_letzteLage = lage;
					L("aim: " + lage + " gogglesOn=" + haupt.On);
				}
				if (kameraAn && _zielt && haupt.On)
				{
					if (_zielSeit < 0f)
					{
						// every new aim takes the next lens draw point
						_zielSeit = Time.unscaledTime;
						_reiheIndex++;
						_zielBilder = 0;
						L("aim #" + _reiheIndex + " started");
					}
				}
				else
				{
					if (_zielSeit >= 0f) L("aim ended after " + (Time.unscaledTime - _zielSeit).ToString("0.00") + " s");
					_zielSeit = -1f;
				}
				if (_zielSeit >= 0f && WaermebildVisierPlugin.LinsenReihe.Value)
				{
					// Sweep inside ONE short aim: every 10 frames the next lens draw point, a screenshot at frame 7 of each.
					int schritt = _zielBilder / 10;
					if (_zielBilder % 10 == 7 && schritt < 8 && _serienBilder < 48)
					{
						_serienBilder++;
						string o2 = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "WaermebildVisier-diag");
						System.IO.Directory.CreateDirectory(o2);
						string name = "sweep-aim" + _reiheIndex + "-step" + schritt + "-mode" + Modus() + ".png";
						ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(o2, name));
						L("sweep shot " + name + " t=" + (Time.unscaledTime - _zielSeit).ToString("0.00"));
					}
					_zielBilder++;
					return;
				}
				if (!kameraAn || !_zielt)
				{
					_aufnahmeSchluessel = null;
					return;
				}
				string key = "goggles" + (haupt.On ? "On" : "Off") + "-forced" + WaermebildVisierPlugin.OptikZwang.Value
					+ "-mode" + Modus() + "-method" + WaermebildVisierPlugin.OptikWeg.Value + "-" + Steuerung.BildSignatur();
				if (key != _aufnahmeSchluessel)
				{
					_aufnahmeSchluessel = key;
					_aufnahmeSeit = Time.unscaledTime;
					return;
				}
				// 0.35 s after aiming, and a second picture 1 s later; at most 2 per combination
				float dauer = Time.unscaledTime - _aufnahmeSeit;
				string basis = key;
				if (dauer < 0.25f || _aufgenommen.Count >= 40) return;
				if (_aufgenommen.Add(basis + "-a")) key = basis + "-a";
				else if (dauer >= 1.35f && _aufgenommen.Add(basis + "-b")) key = basis + "-b";
				else return;

				string ordner = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "WaermebildVisier-diag");
				System.IO.Directory.CreateDirectory(ordner);
				L("shot " + key + ":");
				var alle = Camera.allCameras;
				for (int i = 0; i < alle.Length; i++)
				{
					Camera c = alle[i];
					if (c == null || c.targetTexture == null) continue;
					string zeile = "  camera '" + c.name + "' enabled=" + c.enabled + " active=" + c.gameObject.activeInHierarchy
						+ " path=" + c.actualRenderingPath + " commandBuffers=" + c.commandBufferCount + " target " + Tex(c.targetTexture);
					if (c.name.Contains("Optic"))
					{
						try { zeile += " | " + Speichern(c.targetTexture, System.IO.Path.Combine(ordner, key + "-opticcam.png")); }
						catch (Exception fehler) { zeile += " | save failed: " + fehler.Message; }
					}
					L(zeile);
				}
				try
				{
					Material m = _sicht != null ? _sicht.Material : null;
					Renderer rr = _sicht != null ? _sicht.Renderer : null;
					string zeile = "  sight renderer '" + (rr != null ? rr.name : "null") + "' forceOff=" + (rr != null && rr.forceRenderingOff)
						+ " material '" + (m != null ? m.name : "null") + "' shader '" + (m != null && m.shader != null ? m.shader.name : "null") + "'";
					if (m != null && m.HasProperty("_MainTex"))
					{
						Texture t = m.mainTexture;
						zeile += " _MainTex " + Tex(t);
						if (t != null) zeile += " | " + Speichern(t, System.IO.Path.Combine(ordner, key + "-lenstex.png"));
					}
					L(zeile);
					Material lm = _linsenMaterial;
					L("  lens draw material '" + (lm != null ? lm.name : "null") + "' shader '" + (lm != null && lm.shader != null ? lm.shader.name : "null") + "'");
				}
				catch (Exception fehler)
				{
					L("  sight info failed: " + fehler.Message);
				}
				ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(ordner, key + "-screen.png"));
			}
			catch (Exception fehler)
			{
				Fehler("Aufnahme", fehler);
			}
		}

		private static bool _freiGemeldet;

		internal static void LinseFreigegeben()
		{
			if (_freiGemeldet) return;
			_freiGemeldet = true;
			L("lens fix active: lens recorded with _ThermalVisionOn = 0 (id " + RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer.ThermalVisionOnId + ")");
		}

		private static string Name(InjectionPoint p)
		{
			return p == null ? "null" : p.name;
		}

		private static bool Selbe(InjectionPoint a, InjectionPoint b)
		{
			if (a == null || b == null) return a == null && b == null;
			return a.Pointer == b.Pointer;
		}

		internal static void Linse(ScopeOverlayRenderer r)
		{
			try
			{
				FeatureContext ctx = r._featureContext;
				ThermalVisionController haupt = Steuerung.Haupt;
				if (ctx == null || haupt == null) return;
				var kamera = ctx.CameraType;
				var hauptKamera = haupt._cameraType;
				if (kamera == null || hauptKamera == null || kamera.Pointer != hauptKamera.Pointer) return;

				ScopeOverlay feature = r._feature;
				ScopeOverlayProfile profil = feature != null ? feature.Profile : null;
				var thermal = haupt._thermalVision?.TryCast<RenderStackStructure.ThermalVisionStructure.ThermalVision>();
				var tProfil = thermal != null ? thermal.Profile : null;
				if (profil == null || tProfil == null) return;

				if (_linseProfil != profil.Pointer)
				{
					_linseProfil = profil.Pointer;
					_linseOriginal = profil._lensInjectionPoint;
					_linseAktuell = _linseOriginal;
					L("lens: profile '" + profil.name + "' lens point '" + Name(_linseOriginal) + "' beforeGBuffer '"
						+ Name(profil._beforeGBufferInjectionPoint) + "' | thermal profile '" + tProfil.name + "' draw '"
						+ Name(tProfil._drawThermalVision) + "' copyGBuffer '" + Name(tProfil._drawThermalCopyGBuffer)
						+ "' noise '" + Name(tProfil._drawThermalNoise) + "' stateBefore '" + Name(tProfil._shaderStateBeforeGBuffer)
						+ "' cleanup '" + Name(tProfil._shaderStateCleanup) + "'");
				}
				if (!_ordnungGemeldet)
				{
					_ordnungGemeldet = true;
					Ordnung();
				}

				IOpticSight sicht = feature.OpticSight;
				_sicht = sicht;
				_zielt = sicht != null && sicht.IsEnabled;
				_linsenMaterial = r._lensMaterial;

				int modus = Modus();
				InjectionPoint ziel = _linseOriginal;
				if (modus != 0 && haupt.On && WaermebildVisierPlugin.Aktiv.Value)
				{
					// looked up once per mode - the search walks all loaded assets
					if (_zielModus != modus)
					{
						_zielModus = modus;
						_zielCache = Ziel(modus, tProfil);
					}
					ziel = _zielCache ?? _linseOriginal;
				}
				string zustand = "mode=" + modus + " gogglesOn=" + haupt.On + " lensBuffer=" + (r._lensCommandBuffer != null)
					+ " point='" + Name(ziel) + "'";
				if (zustand != _letzteLinse)
				{
					_letzteLinse = zustand;
					L("lens: " + zustand);
				}
				var cb = r._lensCommandBuffer;
				bool huelle = modus == 7 && haupt.On && WaermebildVisierPlugin.Aktiv.Value && cb != null;
				if (_huelleAn && (!huelle || !Selbe(ziel, _linseAktuell)))
				{
					// take our two switch buffers away again
					try { ctx.RemoveCommandBuffer(_huellePunkt, _huelleAus); ctx.RemoveCommandBuffer(_huellePunkt, _huelleEin); }
					catch (Exception fehler) { Fehler("Huelle weg", fehler); }
					_huelleAn = false;
					L("lens: thermal switch wrapper removed");
				}
				if (Selbe(ziel, _linseAktuell))
				{
					if (huelle && !_huelleAn)
					{
						// Mode 7: the lens is drawn with the global "thermal vision on" value set to 0, then it is set back to 1.
						if (_huelleAus == null)
						{
							int id = RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer.ThermalVisionOnId;
							_huelleAus = new UnityEngine.Rendering.CommandBuffer();
							_huelleAus.name = "WV lens: thermal off";
							_huelleAus.SetGlobalFloat(id, 0f);
							_huelleEin = new UnityEngine.Rendering.CommandBuffer();
							_huelleEin.name = "WV lens: thermal on";
							_huelleEin.SetGlobalFloat(id, 1f);
							L("lens: global thermal value now (outside rendering) = " + Shader.GetGlobalFloat(id));
						}
						try
						{
							ctx.RemoveCommandBuffer(ziel, cb);
							ctx.AddCommandBuffer(ziel, _huelleAus);
							ctx.AddCommandBuffer(ziel, cb);
							ctx.AddCommandBuffer(ziel, _huelleEin);
							_huellePunkt = ziel;
							_huelleAn = true;
							L("lens: thermal switch wrapper added at '" + Name(ziel) + "'");
						}
						catch (Exception fehler) { Fehler("Huelle", fehler); }
					}
					return;
				}

				if (cb != null)
				{
					try { ctx.RemoveCommandBuffer(_linseAktuell, cb); }
					catch (Exception fehler) { Fehler("Linse Remove", fehler); }
					try { ctx.AddCommandBuffer(ziel, cb); }
					catch (Exception fehler) { Fehler("Linse Add", fehler); }
				}
				profil._lensInjectionPoint = ziel;
				L("lens: moved '" + Name(_linseAktuell) + "' -> '" + Name(ziel) + "'");
				_linseAktuell = ziel;
			}
			catch (Exception fehler)
			{
				Fehler("Linse", fehler);
			}
		}

		private static InjectionPoint Ziel(int modus,
			RenderStackStructure.ThermalVisionStructure.ThermalVisionProfile tProfil)
		{
			InjectionPoint draw = tProfil._drawThermalVision;
			if (modus == 7) return null; // stays at the game's own point
			if (modus == 1) return draw;
			if (modus == 4) return tProfil._drawThermalNoise;
			var profile = Resources.FindObjectsOfTypeAll<RenderOrderProfile>();
			if (modus >= 5)
			{
				string gesucht = modus == 5 ? "PostEffect" : "AfterEverything";
				for (int i = 0; i < profile.Length; i++)
				{
					var s2 = profile[i]._collections;
					for (int k = 0; s2 != null && k < s2.Length; k++)
					{
						var p2 = s2[k] != null ? s2[k]._points : null;
						for (int p = 0; p2 != null && p < p2.Length; p++)
						{
							if (p2[p] != null && p2[p].name == gesucht) return p2[p];
						}
					}
				}
				return null;
			}
			for (int i = 0; i < profile.Length; i++)
			{
				var sammlungen = profile[i]._collections;
				if (sammlungen == null) continue;
				for (int k = 0; k < sammlungen.Length; k++)
				{
					var punkte = sammlungen[k] != null ? sammlungen[k]._points : null;
					if (punkte == null) continue;
					for (int p = 0; p < punkte.Length; p++)
					{
						if (!Selbe(punkte[p], draw)) continue;
						if (modus == 3) return punkte[punkte.Length - 1];
						// modus 2: the next point, also across the end of this camera event
						if (p + 1 < punkte.Length) return punkte[p + 1];
						for (int n = k + 1; n < sammlungen.Length; n++)
						{
							var weiter = sammlungen[n] != null ? sammlungen[n]._points : null;
							if (weiter != null && weiter.Length > 0) return weiter[0];
						}
						return draw;
					}
				}
			}
			return null;
		}

		private static void Ordnung()
		{
			try
			{
				var profile = Resources.FindObjectsOfTypeAll<RenderOrderProfile>();
				for (int i = 0; i < profile.Length; i++)
				{
					var sammlungen = profile[i]._collections;
					L("render order profile '" + profile[i].name + "' events=" + (sammlungen != null ? sammlungen.Length : 0));
					if (sammlungen == null) continue;
					for (int k = 0; k < sammlungen.Length; k++)
					{
						if (sammlungen[k] == null) continue;
						var punkte = sammlungen[k]._points;
						var sb = new StringBuilder("  " + sammlungen[k]._cameraEvent + ":");
						for (int p = 0; punkte != null && p < punkte.Length; p++)
						{
							sb.Append(' ').Append(Name(punkte[p])).Append(';');
						}
						L(sb.ToString());
					}
				}
			}
			catch (Exception fehler)
			{
				Fehler("Ordnung", fehler);
			}
		}

		// ---------- what sits on the cameras ----------

		private static void AlleKameras()
		{
			try
			{
				var alle = Camera.allCameras;
				var sb = new StringBuilder("cameras:");
				for (int i = 0; i < alle.Length; i++)
				{
					Camera c = alle[i];
					if (c == null) continue;
					sb.Append(" '").Append(c.name).Append("' depth=").Append(c.depth)
						.Append(c.targetTexture != null ? " ->texture" : "").Append(';');
				}
				L(sb.ToString());
			}
			catch (Exception fehler)
			{
				Fehler("AlleKameras", fehler);
			}
		}

		private static void Kamera(string wer, Camera cam)
		{
			try
			{
				if (cam == null)
				{
					L(wer + " camera: null");
					return;
				}
				var teile = cam.GetComponents<Component>();
				var sb = new StringBuilder(wer + " camera '" + cam.name + "' path=" + cam.actualRenderingPath
					+ " commandBuffers=" + cam.commandBufferCount + " components:");
				for (int i = 0; i < teile.Length; i++)
				{
					Component c = teile[i];
					if (c == null) continue;
					sb.Append(' ').Append(Typ(c));
					Behaviour b = c.TryCast<Behaviour>();
					if (b != null && !b.enabled) sb.Append("(off)");
					sb.Append(';');
				}
				L(sb.ToString());
			}
			catch (Exception fehler)
			{
				Fehler("Kamera " + wer, fehler);
			}
		}

		// ---------- fence shaders ----------

		private static void Zaun()
		{
			try
			{
				const string kaputt = "p0/Reflective/Bumped Specular SMap Transparent Cutoff";
				const string ersatz = "p0/Cutout/Bumped Diffuse";
				var alle = Resources.FindObjectsOfTypeAll<Material>();
				var zahl = new Dictionary<string, int>();
				int nKaputt = 0, nErsatz = 0;
				for (int i = 0; i < alle.Length; i++)
				{
					Material m = alle[i];
					if (m == null) continue;
					Shader s = m.shader;
					if (s == null) continue;
					string name = s.name;
					if (name == kaputt) nKaputt++;
					if (name == ersatz) nErsatz++;
					string mn = m.name ?? "";
					bool zaun = mn.IndexOf("fence", StringComparison.OrdinalIgnoreCase) >= 0
						|| mn.IndexOf("setka", StringComparison.OrdinalIgnoreCase) >= 0
						|| mn.IndexOf("rabica", StringComparison.OrdinalIgnoreCase) >= 0;
					if (zaun || name.IndexOf("Cutoff", StringComparison.OrdinalIgnoreCase) >= 0
						|| name.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						string k = name + (zaun ? "  [fence material e.g. " + mn + "]" : "");
						if (zaun)
						{
							// one line per shader, not per material
							k = name + "  [fence]";
						}
						zahl.TryGetValue(k, out int n);
						zahl[k] = n + 1;
					}
				}
				L("materials: " + alle.Length + " total, broken shader '" + kaputt + "': " + nKaputt
					+ ", replacement '" + ersatz + "': " + nErsatz
					+ ", Shader.Find(broken)=" + (Shader.Find(kaputt) != null)
					+ ", Shader.Find(replacement)=" + (Shader.Find(ersatz) != null));
				var liste = new List<KeyValuePair<string, int>>(zahl);
				liste.Sort((a, b) => b.Value.CompareTo(a.Value));
				for (int i = 0; i < liste.Count && i < 30; i++)
				{
					L("  shader " + liste[i].Value + "x " + liste[i].Key);
				}
			}
			catch (Exception fehler)
			{
				Fehler("Zaun", fehler);
			}
		}

		// ---------- heartbeat: which methods run at all ----------

		private static void Takt()
		{
			float jetzt = Time.realtimeSinceStartup;
			if (jetzt < _naechsterTakt) return;
			_naechsterTakt = jetzt + 5f;
			// Only whether a method runs matters, not how often - so the line rarely changes.
			string muster = "runs: controller.Update=" + (_zController > 0)
				+ " collimatorCrosshair=" + (_zPunkt > 0)
				+ " collimatorMask=" + (_zPunktMaske > 0)
				+ " | any thermal on=" + _irgendeinerAn;
			if (muster != _letzterTakt)
			{
				_letzterTakt = muster;
				L(muster + "  (calls in 5 s: " + _zController + "/" + _zPunkt + "/" + _zPunktMaske + ")");
			}
			_zController = _zPunkt = _zPunktMaske = 0;
			_irgendeinerAn = false;
			foreach (var e in _controller)
			{
				if (e.Value.Contains(" On=True")) { _irgendeinerAn = true; break; }
			}
		}
	}

	internal class DiagControllerStartSwitchPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.StartSwitch));
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance, bool on)
		{
			Diagnose.ControllerRuf(__instance, "StartSwitch", on, on);
		}
	}

	internal class DiagControllerSetImmediatePatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ThermalVisionController), nameof(ThermalVisionController.SetImmediate));
		}

		[PatchPostfix]
		private static void Nachher(ThermalVisionController __instance, bool on)
		{
			Diagnose.ControllerRuf(__instance, "SetImmediate", on, on);
		}
	}

	internal class DiagLinsePatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(ScopeOverlayRenderer), nameof(ScopeOverlayRenderer.Render));
		}

		[PatchPostfix]
		private static void Nachher(ScopeOverlayRenderer __instance)
		{
			Diagnose.Linse(__instance);
		}
	}

	internal class DiagThermalRenderPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer),
				nameof(RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer.Render));
		}

		[PatchPostfix]
		private static void Nachher(RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer __instance)
		{
			Diagnose.ThermalRender(__instance);
		}
	}

	// Is the reticle of red dot / holo sights drawn at all while thermal is on?
	internal class DiagPunktPatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer),
				nameof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer.DrawCollimatorCrosshair));
		}

		[PatchPostfix]
		private static void Nachher()
		{
			Diagnose.Punkt();
		}
	}

	internal class DiagPunktMaskePatch : ModulePatch
	{
		protected override MethodBase GetTargetMethod()
		{
			return AccessTools.Method(typeof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer),
				nameof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer.DrawCollimatorMask));
		}

		[PatchPostfix]
		private static void Nachher()
		{
			Diagnose.PunktMaske();
		}
	}
}
#endif
