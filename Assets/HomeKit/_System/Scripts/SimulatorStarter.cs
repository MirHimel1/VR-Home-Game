using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;

/// <summary>
/// Decides how the scene is controlled. It sits on the VR_Player prefab.
/// With a headset: VR. Without one: normal PC game controls (see PcControls).
/// </summary>
[DefaultExecutionOrder(-32000)]
public class SimulatorStarter : MonoBehaviour
{
    public enum Mode { Automatic, AlwaysPcControls, HeadsetOnly, UnitySimulator }

    [Tooltip("Automatic: VR when a headset is running, otherwise mouse and keyboard.")]
    public Mode useSimulator = Mode.Automatic;

    [Tooltip("Only used by Unity Simulator, which moves each VR controller separately.")]
    public GameObject simulatorPrefab;

    private void Awake()
    {
        if (useSimulator == Mode.HeadsetOnly) return;

        XRGeneralSettings xr = XRGeneralSettings.Instance;
        bool headset = xr != null && xr.Manager != null && xr.Manager.activeLoader != null;
        if (headset && useSimulator == Mode.Automatic) return;

        if (useSimulator != Mode.UnitySimulator || simulatorPrefab == null)
        {
            gameObject.AddComponent<PcControls>();
            return;
        }

        GameObject go = Instantiate(simulatorPrefab);
        go.name = simulatorPrefab.name;
        XRInteractionSimulator sim = go.GetComponentInChildren<XRInteractionSimulator>();
        if (sim != null) sim.leftDeviceActionsInput.bypass = new LeftHandKey(sim);
    }

    /// Unity's simulator leaves the left stick pushed when Shift is let go before the walk key,
    /// so the player walks forever. This keeps the left hand chosen until its keys are released.
    private class LeftHandKey : IXRInputButtonReader
    {
        private readonly XRInteractionSimulator sim;
        private bool left, wasBusy;
        private int frame = -1;

        public LeftHandKey(XRInteractionSimulator simulator) { sim = simulator; }

        public bool ReadIsPerformed()
        {
            if (frame == Time.frameCount) return left;
            frame = Time.frameCount;
            if (!wasBusy) left = sim.leftDeviceActionsInput.ReadIsPerformed(); // the real Shift key
            wasBusy = sim.axis2DInput.ReadValue() != Vector2.zero || sim.gripInput.ReadIsPerformed() || sim.triggerInput.ReadIsPerformed();
            return left;
        }

        public bool ReadWasPerformedThisFrame() => sim.leftDeviceActionsInput.ReadWasPerformedThisFrame();
        public bool ReadWasCompletedThisFrame() => sim.leftDeviceActionsInput.ReadWasCompletedThisFrame();
        public float ReadValue() => ReadIsPerformed() ? 1f : 0f;
        public bool TryReadValue(out float value) { value = ReadValue(); return value > 0f; }
    }
}
