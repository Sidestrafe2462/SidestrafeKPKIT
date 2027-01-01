using System;
using System.Collections.Generic;
using System.Reflection;
using KSP.UI.Screens.Flight;
using UnityEngine;

[assembly: AssemblyTitle("OnScreenPortraits")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: KSPAssembly("OnScreenPortraits", 1, 0, 0)]

namespace OnScreenPortraits
{
    /// <summary>
    /// KerbalEVA starts its five portrait cameras whenever its vessel becomes active, whether or not
    /// its portrait is on screen. This stops the ones that are not. The game itself starts a portrait
    /// again, through SetVisibleInPortrait(true), when it scrolls into view.
    /// Seated cabin crew (the Kerbal class) already behave this way and are left alone.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class OnScreenPortraitsAddon : MonoBehaviour
    {
        private const string LogTag = "[OnScreenPortraits] ";
        private const float RescanInterval = 1f;
        private const BindingFlags InstanceField = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Neither field is public. The first is non-null while the portrait cameras are running.
        private static readonly FieldInfo updateCoroutine = typeof(KerbalEVA).GetField("updateAvatarCoroutine", InstanceField);
        private static readonly FieldInfo portraitVisible = typeof(KerbalPortrait).GetField("visible", InstanceField);

        private readonly List<KerbalEVA> kerbals = new List<KerbalEVA>();
        private float nextScan;
        private int lastLoggedCount = -1;

        private void Start()
        {
            if (updateCoroutine == null || portraitVisible == null || portraitVisible.FieldType != typeof(bool))
            {
                Debug.LogError(LogTag + "This KSP version's portrait code is different. The mod is off.");
                enabled = false;
                return;
            }
            GameEvents.onVesselChange.Add(OnVesselEvent);
            GameEvents.onVesselWasModified.Add(OnVesselEvent);
            Debug.Log(LogTag + "Running.");
        }

        private void OnDestroy()
        {
            GameEvents.onVesselChange.Remove(OnVesselEvent);
            GameEvents.onVesselWasModified.Remove(OnVesselEvent);
        }

        private void OnVesselEvent(Vessel vessel)
        {
            nextScan = 0f;
        }

        // Coroutines resume between Update and LateUpdate, so one started this frame is caught here.
        private void LateUpdate()
        {
            if (!FlightGlobals.ready || KerbalPortraitGallery.Instance == null)
                return;

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + RescanInterval;
                Rescan(FlightGlobals.ActiveVessel);
            }

            int stopped = 0;
            for (int i = 0; i < kerbals.Count; i++)
            {
                KerbalEVA kerbal = kerbals[i];
                if (kerbal == null || updateCoroutine.GetValue(kerbal) == null || IsOnScreen(kerbal))
                    continue;
                kerbal.SetVisibleInPortrait(false);
                stopped++;
            }

            if (stopped > 0 && stopped != lastLoggedCount)
            {
                lastLoggedCount = stopped;
                Debug.Log(LogTag + "Stopped " + stopped + " off-screen portrait(s) of " + kerbals.Count + ".");
            }
        }

        private void Rescan(Vessel vessel)
        {
            kerbals.Clear();
            if (vessel == null)
                return;
            for (int i = 0; i < vessel.parts.Count; i++)
            {
                KerbalEVA kerbal = vessel.parts[i].FindModuleImplementing<KerbalEVA>();
                if (kerbal != null)
                    kerbals.Add(kerbal);
            }
        }

        private static bool IsOnScreen(KerbalEVA kerbal)
        {
            if (!GameSettings.EVA_SHOW_PORTRAIT)
                return false;
            KerbalPortrait portrait = KerbalPortraitGallery.Instance.GetPortrait(kerbal);
            return portrait != null && (bool)portraitVisible.GetValue(portrait);
        }
    }
}
