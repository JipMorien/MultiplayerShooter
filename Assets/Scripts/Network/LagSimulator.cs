using Unity.Collections;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;

// Simulates a bad connection (extra ping, jitter, packet loss),
// so you can measure on a local network how the game behaves
// under internet conditions. Pick a preset in the menu before you host/join.
//
// Unity Transport's built-in simulator no longer works in this version
// without the Multiplayer Tools package, so we build the driver ourselves,
// with the default settings plus the simulator stage.
public class LagSimulator : INetworkStreamDriverConstructor
{
    public struct Preset
    {
        public string Name;
        public int ExtraRttMs;   // extra round-trip ping
        public int JitterMs;     // random variation per packet
        public int LossPercent;  // chance a packet is dropped, per direction

        public Preset(string name, int extraRttMs, int jitterMs, int lossPercent)
        {
            Name = name;
            ExtraRttMs = extraRttMs;
            JitterMs = jitterMs;
            LossPercent = lossPercent;
        }
    }

    public static readonly Preset[] Presets =
    {
        new Preset("Off", 0, 0, 0),
        new Preset("Good (50 ms)", 50, 5, 0),
        new Preset("Fair (100 ms, 1%)", 100, 10, 1),
        new Preset("Bad (200 ms, 5%)", 200, 30, 5),
        new Preset("Very bad (350 ms, 10%)", 350, 60, 10),
    };

    public static int PresetIndex { get; private set; }

    public static Preset Current => Presets[PresetIndex];

    public static void SetPreset(int index)
    {
        PresetIndex = (index % Presets.Length + Presets.Length) % Presets.Length;
    }

    // Must be called right before StartHost/StartClient.
    public static void Apply()
    {
        UnityTransport.s_DriverConstructor = PresetIndex == 0 ? null : new LagSimulator();
    }

    public static string StatusLine()
    {
        Unity.Netcode.NetworkManager nm = Unity.Netcode.NetworkManager.Singleton;

        if (PresetIndex == 0 || nm == null || !nm.IsListening)
            return null;

        return "Simulator: " + Current.Name;
    }

    public void CreateDriver(
        UnityTransport transport,
        out NetworkDriver driver,
        out NetworkPipeline unreliableFragmentedPipeline,
        out NetworkPipeline unreliableSequencedFragmentedPipeline,
        out NetworkPipeline reliableSequencedPipeline)
    {
        Preset preset = Current;
        NetworkSettings settings = transport.GetDefaultNetworkSettings();

        // The delay applies to both sending and receiving,
        // so half per direction gives the chosen extra ping.
        settings.WithSimulatorStageParameters(
            maxPacketCount: 1000,
            mode: ApplyMode.AllPackets,
            packetDelayMs: preset.ExtraRttMs / 2,
            packetJitterMs: preset.JitterMs / 2,
            packetDropPercentage: preset.LossPercent,
            randomSeed: (uint)System.Environment.TickCount);

        // Same network interface the transport would pick itself (UDP or WebSocket).
        if (transport.UseWebSockets)
            driver = NetworkDriver.Create(new WebSocketNetworkInterface(), settings);
        else
            driver = NetworkDriver.Create(new UDPNetworkInterface(), settings);

        transport.GetDefaultPipelineConfigurations(
            ref driver,
            out NativeArray<NetworkPipelineStageId> unreliableFragmented,
            out NativeArray<NetworkPipelineStageId> unreliableSequencedFragmented,
            out NativeArray<NetworkPipelineStageId> reliableSequenced);

        unreliableFragmentedPipeline = driver.CreatePipeline(WithSimulator(unreliableFragmented));
        unreliableSequencedFragmentedPipeline = driver.CreatePipeline(WithSimulator(unreliableSequencedFragmented));
        reliableSequencedPipeline = driver.CreatePipeline(WithSimulator(reliableSequenced));
    }

    // Simulator at the end of every pipeline, just like Unity does itself.
    private static NativeArray<NetworkPipelineStageId> WithSimulator(NativeArray<NetworkPipelineStageId> stages)
    {
        NativeArray<NetworkPipelineStageId> result =
            new NativeArray<NetworkPipelineStageId>(stages.Length + 1, Allocator.Temp);

        NativeArray<NetworkPipelineStageId>.Copy(stages, result, stages.Length);
        result[stages.Length] = NetworkPipelineStageId.Get<SimulatorPipelineStage>();

        return result;
    }
}
