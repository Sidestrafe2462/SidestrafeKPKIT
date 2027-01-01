using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

[assembly: AssemblyTitle("HideIdleJetpacks")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: KSPAssembly("HideIdleJetpacks", 1, 0, 0)]

namespace HideIdleJetpacks
{
    /// <summary>
    /// Hides a Kerbal's jetpack while it is stowed and the Kerbal could safely take their helmet off,
    /// using the game's own helmet check. Whatever is worn behind the jetpack (parachute or backpack)
    /// is swapped for the game's own model that sits directly on the back.
    /// Only what is drawn changes: the jetpack stays in the inventory and keeps working.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class HideIdleJetpacksAddon : MonoBehaviour
    {
        private const string LogTag = "[HideIdleJetpacks] ";
        private const float ScanInterval = 1f;
        private const float AirCheckInterval = 0.5f;
        private const float StowDelay = 1.5f; // lets the stowing animation finish before hiding

        private class Pack
        {
            public KerbalEVA Kerbal;
            public ModuleEvaChute Chute;
            public bool AirIsSafe;
            public float NextAirCheck;
            public float HideAfter;
            public bool Hidden;
            public readonly List<Renderer> HiddenRenderers = new List<Renderer>();
        }

        private readonly Dictionary<KerbalEVA, Pack> packs = new Dictionary<KerbalEVA, Pack>();
        private readonly List<KerbalEVA> gone = new List<KerbalEVA>();
        private float nextScan;
        private int lastLoggedHidden;

        private void Start()
        {
            GameEvents.onCrewOnEva.Add(OnCrewOnEva);
            GameEvents.onVesselLoaded.Add(OnVesselEvent);
            GameEvents.onVesselWasModified.Add(OnVesselEvent);
            Debug.Log(LogTag + "Running.");
        }

        private void OnDestroy()
        {
            GameEvents.onCrewOnEva.Remove(OnCrewOnEva);
            GameEvents.onVesselLoaded.Remove(OnVesselEvent);
            GameEvents.onVesselWasModified.Remove(OnVesselEvent);
        }

        // Turning the component off puts every jetpack back.
        private void OnDisable()
        {
            foreach (Pack pack in packs.Values)
            {
                if (pack.Kerbal != null && pack.Hidden)
                    Show(pack);
            }
            packs.Clear();
            nextScan = 0f;
        }

        private void OnCrewOnEva(GameEvents.FromToAction<Part, Part> action)
        {
            nextScan = 0f;
        }

        private void OnVesselEvent(Vessel vessel)
        {
            nextScan = 0f;
        }

        private void LateUpdate()
        {
            if (!FlightGlobals.ready)
                return;

            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                Scan();
            }

            int hidden = 0;
            foreach (Pack pack in packs.Values)
            {
                if (pack.Kerbal == null)
                    continue;
                UpdatePack(pack, now);
                if (pack.Hidden)
                    hidden++;
            }

            if (hidden != lastLoggedHidden)
            {
                lastLoggedHidden = hidden;
                Debug.Log(LogTag + "Jetpacks hidden: " + hidden + " of " + packs.Count + " Kerbal(s).");
            }
        }

        private void Scan()
        {
            gone.Clear();
            foreach (KerbalEVA kerbal in packs.Keys)
            {
                if (kerbal == null)
                    gone.Add(kerbal);
            }
            for (int i = 0; i < gone.Count; i++)
                packs.Remove(gone[i]);

            List<Vessel> vessels = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < vessels.Count; i++)
            {
                Vessel vessel = vessels[i];
                if (vessel == null)
                    continue;
                for (int j = 0; j < vessel.parts.Count; j++)
                {
                    KerbalEVA kerbal = vessel.parts[j].FindModuleImplementing<KerbalEVA>();
                    if (kerbal == null || packs.ContainsKey(kerbal) || kerbal.JetpackTransform == null)
                        continue;
                    Pack pack = new Pack();
                    pack.Kerbal = kerbal;
                    pack.Chute = kerbal.GetComponent<ModuleEvaChute>();
                    packs.Add(kerbal, pack);
                }
            }
        }

        private static void UpdatePack(Pack pack, float now)
        {
            KerbalEVA kerbal = pack.Kerbal;

            // Pressure and temperature are not dependable while a vessel is on rails, so keep the last answer.
            if (now >= pack.NextAirCheck && kerbal.vessel != null && !kerbal.vessel.packed)
            {
                pack.NextAirCheck = now + AirCheckInterval;
                // The game uses a safety margin for taking a helmet off and none for dying without one.
                // Using both stops the jetpack flickering at the edge.
                pack.AirIsSafe = pack.AirIsSafe ? !kerbal.WillDieWithoutHelmet() : kerbal.CanSafelyRemoveHelmet();
            }

            if (kerbal.JetpackDeployed)
                pack.HideAfter = now + StowDelay;

            // Never swap models around an open or armed parachute.
            if (pack.Chute != null && pack.Chute.deploymentState != ModuleParachute.deploymentStates.STOWED
                && pack.Chute.deploymentState != ModuleParachute.deploymentStates.CUT)
                return;

            bool hide = pack.AirIsSafe && kerbal.HasJetpack && !kerbal.JetpackDeployed && now >= pack.HideAfter;
            if (hide)
            {
                if (!pack.Hidden)
                    HideJetpack(pack);
                // Every frame, because the game puts its own choice back when the inventory changes.
                UseModelsWithoutJetpack(pack);
            }
            else if (pack.Hidden)
            {
                Show(pack);
            }
        }

        private static void HideJetpack(Pack pack)
        {
            pack.Hidden = true;
            pack.HiddenRenderers.Clear();
            Renderer[] renderers = pack.Kerbal.JetpackTransform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                // Meshes only, so thruster exhaust is left alone.
                if (!renderer.enabled || !(renderer is SkinnedMeshRenderer || renderer is MeshRenderer))
                    continue;
                if (IsOtherPack(pack.Kerbal, renderer.transform))
                    continue;
                renderer.enabled = false;
                pack.HiddenRenderers.Add(renderer);
            }
        }

        private static void Show(Pack pack)
        {
            pack.Hidden = false;
            for (int i = 0; i < pack.HiddenRenderers.Count; i++)
            {
                if (pack.HiddenRenderers[i] != null)
                    pack.HiddenRenderers[i].enabled = true;
            }
            pack.HiddenRenderers.Clear();

            // Without a jetpack in the inventory, the game has already chosen the right models.
            KerbalEVA kerbal = pack.Kerbal;
            if (!kerbal.HasJetpack)
                return;
            if (Swap(kerbal.ChuteStTransform, kerbal.ChuteJetpackTransform) && pack.Chute != null)
                pack.Chute.SetCanopy(kerbal.ChuteJetpackTransform);
            Swap(kerbal.BackpackStTransform, kerbal.BackpackTransform);
        }

        private static void UseModelsWithoutJetpack(Pack pack)
        {
            KerbalEVA kerbal = pack.Kerbal;
            if (Swap(kerbal.ChuteJetpackTransform, kerbal.ChuteStTransform) && pack.Chute != null)
                pack.Chute.SetCanopy(kerbal.ChuteStTransform);
            Swap(kerbal.BackpackTransform, kerbal.BackpackStTransform);
        }

        private static bool Swap(Transform from, Transform to)
        {
            if (from == null || to == null || !from.gameObject.activeSelf)
                return false;
            from.gameObject.SetActive(false);
            to.gameObject.SetActive(true);
            return true;
        }

        private static bool IsOtherPack(KerbalEVA kerbal, Transform transform)
        {
            return IsUnder(transform, kerbal.ChuteJetpackTransform) || IsUnder(transform, kerbal.ChuteStTransform)
                || IsUnder(transform, kerbal.BackpackTransform) || IsUnder(transform, kerbal.BackpackStTransform);
        }

        private static bool IsUnder(Transform transform, Transform parent)
        {
            return parent != null && transform.IsChildOf(parent);
        }
    }
}
